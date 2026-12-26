# Compila e roda os testes ao mesmo tempo. Uso: .\testar.ps1  ou  .\testar.ps1 MenuTest,FullTest
# As imagens das telas e dos visuais ficam em %TEMP%\NovaHudTestes.
param([string[]]$Testes)
$src = "$PSScriptRoot\..\src"; $out = "$env:TEMP\NovaHudTestes"; $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not $Testes) { $Testes = Get-ChildItem $PSScriptRoot -Filter *Test.cs | ForEach-Object BaseName }
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item "$PSScriptRoot\*.txt" $out # gravação do F1 25 usada pelo ActivityTest
$common = @('/nologo', '/codepage:65001', '/platform:x64', "/lib:$fw\WPF", "/resource:$src\Menu.xaml,Menu.xaml",
    "/resource:$src\Theme.xaml,Theme.xaml", "/resource:$PSScriptRoot\..\instalador\Setup.xaml,Setup.xaml", "/resource:$src\PawnIO.Modules.txt,PawnIO.Modules.txt", "$PSScriptRoot\..\instalador\*.cs", "/resource:$src\Session.xaml,Session.xaml", '/r:WindowsBase.dll', '/r:PresentationCore.dll',
    '/r:PresentationFramework.dll', '/r:System.Xaml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', "$src\*.cs")
$builds = foreach ($t in $Testes) {
    Remove-Item "$out\$t.exe", "$out\$t.out", "$out\$t.err" -ErrorAction SilentlyContinue
    $list = @("/main:$t", "/out:$out\$t.exe") + $common + "$PSScriptRoot\$t.cs" | ForEach-Object { "`"$_`"" }
    Start-Process "$fw\csc.exe" $list -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\$t.build"
}
$builds | Wait-Process -Timeout 60
$runs = foreach ($t in $Testes) {
    if (Test-Path "$out\$t.exe") {
        Start-Process "$out\$t.exe" "`"$out`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\$t.out" -RedirectStandardError "$out\$t.err"
    }
}
$runs | Wait-Process -Timeout 60
$bad = $false
foreach ($t in $Testes) {
    $err = if (Test-Path "$out\$t.exe") { Get-Content "$out\$t.err" } else { Get-Content "$out\$t.build" | Select-String 'error' }
    $fail = Get-Content "$out\$t.out" -ErrorAction SilentlyContinue | Select-String 'FALHA' -CaseSensitive
    if ($err -or $fail) { $bad = $true; "FALHOU  $t"; $err | Select-Object -First 8; $fail } else { "ok      $t" }
}
if ($bad) { exit 1 }
