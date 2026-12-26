# Compila com o compilador C# que ja vem no Windows. Nao baixa nada.
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = "$PSScriptRoot\NovaHud.exe"
$old = "$PSScriptRoot\NovaHud.old.exe"
# O Windows deixa renomear um .exe em uso, entao da para compilar com o overlay aberto.
Remove-Item $old -ErrorAction SilentlyContinue
if (Test-Path $exe) { Move-Item $exe $old -Force }
# Modulo assinado do PawnIO para ler a temperatura do Ryzen; sem ele, o resto funciona igual.
$module = "$PSScriptRoot\src\AMDFamily17.bin"
$extra = @(); if (Test-Path $module) { $extra += "/resource:$module,AMDFamily17.bin" }
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ `
    "/out:$exe" "/win32manifest:$PSScriptRoot\src\app.manifest" "/lib:$fw\WPF" "/resource:$PSScriptRoot\src\Menu.xaml,Menu.xaml" `
    "/resource:$PSScriptRoot\src\Theme.xaml,Theme.xaml" "/resource:$PSScriptRoot\src\Session.xaml,Session.xaml" `
    /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll $extra "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -eq 0) {
    Remove-Item $old -ErrorAction SilentlyContinue
    "OK: $exe"
} else {
    if (Test-Path $old) { Move-Item $old $exe -Force }
    exit 1
}