# Compila com o compilador C# que ja vem no Windows. Nao baixa nada.
# Com -Instalador, cria tambem o NovaHud-Instalador.exe, para levar a outros PCs.
param([switch]$Instalador)
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$src = "$PSScriptRoot\src"
$common = @('/nologo', '/codepage:65001', '/target:winexe', '/platform:x64', '/optimize+', "/lib:$fw\WPF", "/win32icon:$src\NovaHud.ico",
    "/resource:$src\Theme.xaml,Theme.xaml", '/r:WindowsBase.dll', '/r:PresentationCore.dll', '/r:PresentationFramework.dll',
    '/r:System.Xaml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll')
$program = @('/main:NovaHud.Program', "/win32manifest:$src\app.manifest", "/resource:$src\Menu.xaml,Menu.xaml", "/resource:$src\Session.xaml,Session.xaml")

function Build-Exe([string]$exe, [string[]]$extra, [string[]]$more) {
    $old = $exe -replace '\.exe$', '.old.exe'
    # O Windows deixa renomear um .exe em uso, entao da para compilar com o overlay aberto.
    Remove-Item $old -ErrorAction SilentlyContinue
    if (Test-Path $exe) { Move-Item $exe $old -Force }
    & "$fw\csc.exe" "/out:$exe" $extra $common "$src\*.cs" $more
    if ($LASTEXITCODE -eq 0) { Remove-Item $old -ErrorAction SilentlyContinue; "OK: $exe"; return }
    if (Test-Path $old) { Move-Item $old $exe -Force }
    exit 1
}

# Modulo assinado do PawnIO para ler a temperatura do Ryzen; sem ele, o resto funciona igual.
$module = "$src\AMDFamily17.bin"
$extra = $program; if (Test-Path $module) { $extra += "/resource:$module,AMDFamily17.bin" }
Build-Exe "$PSScriptRoot\NovaHud.exe" $extra

if ($Instalador) {
    # O programa do instalador vai sem o modulo, que e de terceiros.
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('NovaHud-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $tmp | Out-Null
    try {
        Build-Exe "$tmp\NovaHud.exe" $program
        (Get-Content "$src\app.manifest" -Raw).Replace('asInvoker', 'requireAdministrator') | Out-File "$tmp\setup.manifest" -Encoding utf8
        Build-Exe "$PSScriptRoot\NovaHud-Instalador.exe" @('/main:NovaHud.Setup', "/win32manifest:$tmp\setup.manifest",
            "/resource:$PSScriptRoot\instalador\Setup.xaml,Setup.xaml", "/resource:$tmp\NovaHud.exe,NovaHud.exe") "$PSScriptRoot\instalador\Setup.cs"
    } finally { Remove-Item $tmp -Recurse -Force }
}
