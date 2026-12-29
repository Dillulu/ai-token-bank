[CmdletBinding()]
param([switch]$Test,[switch]$Render)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $compiler = "$framework\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires x64 Windows with .NET Framework 4.8.' }
    $out = Join-Path $PSScriptRoot 'bin'
    if (!(Test-Path -LiteralPath $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
    if ((Get-Item -LiteralPath $out).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unsafe output directory.' }
    $common = @('/nologo','/warn:4','/warnaserror+','/optimize+','/platform:x64','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:Microsoft.CSharp.dll')
    $core = @('Version.cs','Identity.cs','Index.cs','OpenCode.cs','Limits.cs')
    $desktop = @('/target:winexe','/win32manifest:Bank.manifest','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','Stats.cs','Glass.cs','Face.cs','Window.cs','Startup.cs')
    $ui = @("/r:$framework\WPF\UIAutomationClient.dll","/r:$framework\WPF\UIAutomationTypes.dll","/r:$framework\WPF\WindowsBase.dll")
    function Build-TokenBankTarget([string]$Name,[string[]]$Sources) {
        & $compiler @common "/out:bin\$Name.exe" @Sources @core
        if ($LASTEXITCODE) { throw "$Name build failed." }
    }
    Build-TokenBankTarget 'TokenBank' $desktop
    Build-TokenBankTarget 'ProviderSync' ($ui + 'ProviderSync.cs')
    Build-TokenBankTarget 'Demo' ($desktop + @('/define:DEMO','tests\Demo.cs'))
    Build-TokenBankTarget 'Audit' @('Stats.cs','Audit.cs')
    Build-TokenBankTarget 'Tests' ($ui + @('/main:Tests','/r:System.Drawing.dll','Stats.cs','Glass.cs','Face.cs','ProviderSync.cs','Tests.cs','tests\FaceChecks.cs','tests\IntegrationChecks.cs','/r:System.Windows.Forms.dll','Window.cs','Startup.cs','tests\Demo.cs'))
    Build-TokenBankTarget 'Regression' @('/main:Runner','Stats.cs','tests\Runner.cs','tests\qa.cs','tests\extra.cs','tests\quota.cs','tests\fuzz.cs','tests\AccountingChecks.cs','tests\OpenCodeChecks.cs')
    Copy-Item -LiteralPath 'Providers.txt' -Destination $out -Force
    if ($Test) {
        foreach ($check in 'Tests','Regression') {
            & ".\bin\$check.exe"
            if ($LASTEXITCODE) { throw "$check failed." }
        }
    }
    if ($Render) {
        $began=[DateTime]::UtcNow.AddSeconds(-2)
        $job=Start-Process -FilePath "$out\Demo.exe" -ArgumentList '--render' -WindowStyle Hidden -Wait -PassThru
        if ($job.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$out\previews\Accounts.png")) { throw 'Demo render failed.' }
        if((Get-Item -LiteralPath "$out\previews\Accounts.png").LastWriteTimeUtc -lt $began){throw 'Stale demo preview'}
    }
    Write-Output 'Build complete. Outputs are in bin.'
} finally { Pop-Location }
