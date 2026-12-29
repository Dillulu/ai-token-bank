"""Independent, read-only check of the exact byte prefixes seen by Token Bank (Windows)."""
import collections, hashlib, json, pathlib, ctypes, os, msvcrt
from ctypes import wintypes

root = pathlib.Path.home()
cache_path = pathlib.Path(os.environ['LOCALAPPDATA']) / 'AI-Token-Bank/index-v6.json'
create = ctypes.WinDLL("kernel32", use_last_error=True).CreateFileW
create.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p,
                   wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
create.restype = wintypes.HANDLE

def shared_read(path):
    handle = create(str(path), 0x80000000, 7, None, 3, 0x08000000, None)
    if handle == ctypes.c_void_p(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    return os.fdopen(msvcrt.open_osfhandle(handle, os.O_RDONLY | os.O_BINARY), 'rb')

def digest(value):
    return hashlib.sha256(value.encode()).hexdigest().upper()[:24]

def plain(path):
    """Skip junctions and links at any level, including provider roots."""
    if path.drive.startswith('\\\\'):
        return False
    try:
        return all(not (p.lstat().st_file_attributes & 0x400)
                   for p in [*reversed(path.parents), path])
    except OSError:
        return False

def entries(directory, folders):
    try:
        for item in directory.iterdir():
            try:
                if item.lstat().st_file_attributes & 0x400:
                    continue
                if item.is_dir() == folders:
                    yield item
            except OSError:
                continue
    except OSError:
        return

def sources():
    value = os.environ.get("CODEX_HOME", "")
    if len(value) >= 3 and value[1] == ':' and value[2] in '\\/' and pathlib.Path(value).is_absolute():
        codex = pathlib.Path(os.path.abspath(value))
    else:
        codex = root / '.codex'
    for d in ('sessions', 'archived_sessions'):
        base = codex / d
        if not plain(base):
            continue
        pending = [base]
        while pending:
            current = pending.pop()
            pending.extend(entries(current, True))
            for f in entries(current, False):
                if f.suffix.lower() == '.jsonl':
                    yield 'Codex', f
    for d in ('antigravity', 'antigravity-ide'):
        base = root / '.gemini' / d
        brains = [base / 'brain']
        archive = base / 'conversations_archive'
        if plain(archive):
            brains.extend(folder / 'brain' for folder in entries(archive, True))
        for brain in brains:
            if not plain(brain):
                continue
            for folder in entries(brain, True):
                f = folder / '.system_generated/logs/transcript.jsonl'
                if plain(f) and f.is_file():
                    yield 'Antigravity', f

def number(row, name, default=0):
    value = row.get(name)
    if value is None:
        return default
    if type(value) is not int or not 0 <= value <= 10**13:
        raise ValueError('Invalid counter')
    return value

def checkpoint(e, previous):
    payload = e.get('payload')
    if e.get('type') != 'event_msg' or not isinstance(payload, dict) or payload.get('type') != 'token_count':
        return None
    info = payload.get('info')
    usage = info.get('total_token_usage') if isinstance(info, dict) else None
    if not isinstance(usage, dict):
        return None
    inputs = number(usage, 'input_tokens', None)
    output = number(usage, 'output_tokens', None)
    if inputs is None or output is None:
        return None
    fresh, cache, old_output, reasoning = previous
    cached = number(usage, 'cached_input_tokens', cache if inputs >= fresh + cache else 0)
    think = number(usage, 'reasoning_output_tokens', reasoning if output >= old_output else 0)
    if cached > inputs or think > output or number(usage, 'total_tokens', inputs + output) != inputs + output:
        return None
    return inputs - cached, cached, output, think

if not plain(cache_path):
    raise SystemExit('No readable Token Bank index. Run Audit.exe first.')
try:
    with shared_read(cache_path) as stream:
        cache = json.load(stream)
    if not isinstance(cache, dict) or not isinstance(cache.get('Files'), dict):
        raise ValueError('Missing files')
except (ValueError, OSError, RecursionError):
    raise SystemExit('Cannot load the Token Bank index. Run Audit.exe to refresh it.')

seen = set()
totals = collections.Counter()
metered = collections.Counter()
files = collections.Counter()
raw_sum = 0
steps = 0
for kind, f in sources():
    key = digest(str(f).upper())
    if key not in cache['Files']:
        print('New file since snapshot, rerun Audit first')
        continue
    entry = cache['Files'][key]
    seen.add(key)
    remaining = entry['Size']
    fresh = read = out = think = 0
    try:
        source = shared_read(f)
    except OSError:
        raise SystemExit('Source unavailable. Refresh the snapshot and retry.')
    with source as stream:
        while remaining > 0:
            line = stream.readline(remaining)
            if not line:
                raise SystemExit('Source was truncated. Refresh the snapshot and retry.')
            remaining -= len(line)

            if len(line.rstrip(b'\n')) > 16 * 1024 * 1024:
                continue
            if kind == 'Codex' and b'token_count' not in line:
                continue
            try:
                e = json.loads(line)
                if not isinstance(e, dict):
                    continue
                if kind == 'Codex':
                    counters = checkpoint(e, (fresh, read, out, think))
                    if counters is None:
                        continue
                    fresh, read, out, think = counters
                    raw_sum += fresh + read + out
                else:
                    values = [number(e, name) for name in (
                        'input_tokens', 'cache_read_tokens', 'output_tokens', 'reasoning_output_tokens')]
                    if values[3] > values[2]:
                        continue
                    fresh += values[0]
                    read += values[1]
                    out += values[2]
                    think += values[3]
                    steps += int(any(values[:3]))
            except (ValueError, RecursionError):
                continue
    want = [fresh, read, out, think]
    got = [sum(r[k] for r in entry['Rows']) for k in ('Fresh','Read','Output','Think')]
    if want != got:
        raise SystemExit(f'{kind} counter mismatch. Source {want}, index {got}. Refresh and retry.')
    files[kind] += 1
    metered[kind] += int(fresh + read + out > 0)
    totals[kind] += fresh + read + out
expected = {k for k,v in cache['Files'].items() if v['Kind'] in ['Codex','Antigravity']}
if not expected:
    print('SKIP no Codex or Antigravity logs indexed')
    raise SystemExit(0)
if seen != expected:
    raise SystemExit('Indexed sources changed or became unavailable. Refresh the snapshot and retry.')
for k in files:
    print(f'PASS {k} {metered[k]}/{files[k]} measured, {totals[k]:,} tokens')
print(f'PASS {steps:,} Antigravity steps. Naive Codex checkpoint sum rejected: {raw_sum:,}')
print(f'Verified {len(seen)} files before copy filtering. Codex + Antigravity {sum(totals.values()):,}.')
