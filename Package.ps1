[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=$PSScriptRoot
$source=@(
    '.gitignore',
    '.github/workflows/windows.yml',
    'Version.cs',
    'docs/PORTABLE.md',
    'docs/screenshots/compact.png',
    'docs/screenshots/scrub.png',
    'docs/screenshots/Usage.png',
    'docs/screenshots/Accounts.png',
    'docs/screenshots/Limits.png',
    'docs/screenshots/Models.png',
    'docs/screenshots/Recent.png',
    'docs/screenshots/Months.png',
    'docs/screenshots/light.png',
    'docs/screenshots/solid.png',
    'LICENSE',
    'tests/FaceChecks.cs',
    'tests/OpenCodeChecks.cs',
    'tests/AccountingChecks.cs',
    'tests/IntegrationChecks.cs',
    'Audit.cs',
    'Bank.manifest',
    'Build.ps1',
    'Face.cs',
    'Glass.cs',
    'Identity.cs',
    'Index.cs',
    'Limits.cs',
    'OpenCode.cs',
    'Package.ps1',
    'Providers.txt',
    'ProviderSync.cs',
    'README.md',
    'SECURITY.md',
    'Stats.cs',
    'Startup.cs',
    'Tests.cs',
    'Verify.py',
    'Window.cs',
    'docs/QA.md',
    'docs/RELEASE.md',
    'tests/Demo.cs',
    'tests/Runner.cs',
    'tests/extra.cs',
    'tests/fuzz.cs',
    'tests/qa.cs',
    'tests/quota.cs'
)
# Permit only these reviewed demo renders. Never accept arbitrary desktop captures.
$demoHashes=@{
    'docs/screenshots/Accounts.png'='B4BBC3791E4BE205436DBE5DBF9D3132674B9E4250798055031C992578D95505'
    'docs/screenshots/compact.png'='C67F3CA216F94E93B446C5C811BC18DE97E3D78582886FB85A54FD53AEBC4CB5'
    'docs/screenshots/light.png'='A93FE1EF16FA5965A1F51734273AE58BB8CFA5DFC307707ECBF1B8E7728E343F'
    'docs/screenshots/Limits.png'='AF4FA2E47B9A8FA056A64260F015F39D9BCC20EFEC01215841AF391FB8F53A32'
    'docs/screenshots/Models.png'='3C607FFAB2C29BDD32529B4959EAD7596EC4CD121D8B76EF2C04AB36DC453716'
    'docs/screenshots/Months.png'='26BB78F2FC73BA504FE69D2E1E4B8BEB52280DC9A25CAC094634C1EEBAB74D4E'
    'docs/screenshots/Recent.png'='28C7BF0A4AD75C3A13A2DEA43F9712D3726DD91D53438A12B671BD331903B6AC'
    'docs/screenshots/scrub.png'='B7496C3398C093BB67C2CF70CE675FC6E5683D60FF933E2383D06C4661BE058A'
    'docs/screenshots/solid.png'='28E52FB1AC12E8B0DAD87234811550B16DFB758F3D0CEBD9FDEFE5BE2B517612'
    'docs/screenshots/Usage.png'='5E5D16B04DF3A57DBA1A158921F114D5E4D806C2A98AF66620BE2D69C85DAF7E'
}
$privatePatterns=@(
    '-----BEGIN (?:[A-Z0-9 ]+ )?PRIVATE KEY-----',
    '(?:sk-(?:proj-|ant-|svcacct-)?|gh[pousr]_|github_pat_|xox[baprs]-|AIza)[a-zA-Z0-9_-]{20,}',
    '(?:AKIA|ASIA)[A-Z0-9]{16}',
    '(?:Bearer\s+|eyJ)[a-zA-Z0-9_./+=-]{24,}',
    '(?i)(?:api[_-]?key|access[_-]?token|refresh[_-]?token|password|client[_-]?secret)["'']?\s*[:=]\s*["'']?[A-Za-z0-9_./+=-]{8,}',
    '(?i)[A-Z]:[\\/]+Users[\\/]+[^\\/\s]+',
    '(?i)[a-z0-9_.+-]+@(?!(?:example\.com|example\.org)(?![a-z0-9.-]))[a-z0-9.-]+\.[a-z]{2,}'
)
function Assert-ReviewedFile([string]$Relative) {
    $path=$root
    foreach ($segment in ($Relative -split '/')) {
        if ($segment -in '.', '..', '' -or $segment -match '[:\\]') { throw 'Invalid package entry' }
        $path=Join-Path $path $segment
        $part=Get-Item -LiteralPath $path -Force
        if ($part.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing link $Relative" }
    }
    if ($part.PSIsContainer) { throw "Expected regular file $Relative" }
    if ($Relative.EndsWith('.png')){
        if (!$demoHashes.ContainsKey($Relative) -or (Get-FileHash -LiteralPath $path).Hash -ne $demoHashes[$Relative]){throw 'Unreviewed image'}
        return
    }
    $bytes=[IO.File]::ReadAllBytes($path)
    $texts=@([Text.Encoding]::UTF8.GetString($bytes))
    if ($Relative.EndsWith('.exe')) {
        $texts+=[Text.Encoding]::Unicode.GetString($bytes)
        $texts+=[Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1)
    }
    foreach ($content in $texts) {
        foreach ($pattern in $privatePatterns) {
            if ([regex]::IsMatch($content,$pattern)) { throw "Possible private material in $Relative. Inspect locally." }
        }
    }
}
foreach ($f in $source) { Assert-ReviewedFile $f }
& (Join-Path $root 'Build.ps1') -Test
if ($LASTEXITCODE) {throw 'Offline tests failed'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dir=Join-Path $root 'artifacts'
if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unsafe artifacts directory'}
function Write-ReviewedArchive([string]$Name,[string[]]$Files,[bool]$KeepPaths){
    $target=Join-Path $dir "AI-Token-Bank-$Name.zip"
    $temp=Join-Path $dir ([guid]::NewGuid().ToString('N')+'.tmp')
    $hashes=@{}
    try {
        $zip=[IO.Compression.ZipFile]::Open($temp,'Create')
        try {
            foreach ($file in $Files){
                $path=Join-Path $root $file
                $key=if($KeepPaths -and !$file.StartsWith('bin/')){$file}else{[IO.Path]::GetFileName($file)}
                if($Name -eq 'Windows-x64' -and $file -eq 'docs/PORTABLE.md'){$key='README.md'}
                $hashes[$key]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
                Assert-ReviewedFile $file
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,$key) | Out-Null
            }
        } finally { $zip.Dispose() }
        $zip=[IO.Compression.ZipFile]::OpenRead($temp)
        try {
            foreach($required in @('LICENSE','SECURITY.md')){
                if(!$zip.GetEntry($required)){throw "Archive missing $required"}
            }
            if($zip.Entries.Count -ne $Files.Count){throw 'Unexpected file count'}
            foreach($entry in $zip.Entries){
                $stream=$entry.Open()
                try{ $digest=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                finally{ $stream.Dispose() }
                if($digest -ne $hashes[$entry.FullName]){throw 'Archive verification failed'}
                $hashes.Remove($entry.FullName)
            }
            if ($hashes.Count) {throw 'Incomplete archive'}
        } finally { $zip.Dispose() }
        Move-Item -LiteralPath $temp -Destination $target -Force
        Write-Host "Verified $Name ($($Files.Count) files)"
        return ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($target))
    } finally { if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp} }
}
$lines=@(
    Write-ReviewedArchive 'source' $source $true
    Write-ReviewedArchive 'QA' @('bin/Demo.exe','docs/QA.md','LICENSE','SECURITY.md') $false
    Write-ReviewedArchive 'Windows-x64' @('bin/TokenBank.exe','bin/ProviderSync.exe','Providers.txt','docs/PORTABLE.md','LICENSE','SECURITY.md','docs/QA.md','docs/RELEASE.md') $true
)
$lines | Set-Content -LiteralPath (Join-Path $dir 'SHA256SUMS.txt') -Encoding ASCII
$manifest=Get-Content -LiteralPath (Join-Path $dir 'SHA256SUMS.txt')
if($manifest.Count -ne 3){throw 'Incomplete checksum manifest'}
foreach($entry in $manifest){
    if($entry -notmatch '^([0-9a-f]{64})  (AI-Token-Bank-(?:source|QA|Windows-x64)\.zip)$'){throw 'Invalid checksum entry'}
    $digest=$Matches[1]
    $path=Join-Path $dir $Matches[2]
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $digest){throw 'Checksum verification failed'}
}
Write-Host 'Verified SHA256SUMS.txt'
