param([switch]$Test, [switch]$Preview, [string]$Output = 'bin')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $null = New-Item -ItemType Directory -Force -Path $Output
    $dest=(Resolve-Path -LiteralPath $Output).Path
    $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler=Join-Path $fx 'csc.exe'
    if (!(Test-Path $compiler)) { throw 'Microsoft .NET Framework 4.8 x64 is required.' }
    $common = @('/nologo','/optimize+','/codepage:65001','/warn:4','/warnaserror+','/platform:x64',
        '/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll")
    $icon=Join-Path $dest 'Goodnight.ico'
    & $compiler @common "/out:$dest\IconMaker.exe" 'tools\Icon.cs'
    if ($LASTEXITCODE) { throw 'Could not build icon generator.' }
    & "$dest\IconMaker.exe" $icon
    if ($LASTEXITCODE) { throw 'Icon creation failed.' }
    $base = $common + @('/win32manifest:app.manifest',"/win32icon:$icon","/resource:$icon,Icon",
            '/resource:assets\harbor.png,Harbor','/resource:Window.xaml,Window',
            "/resource:FluentUI-LICENSE.txt,FluentUI.License",
            "/resource:NumberFlow-LICENSE.txt,NumberFlow.License",
            'Timer.cs','Program.cs','View.cs','Motion.cs','NumberFlow.cs','Picker.cs','Desktop.cs')
    if ($Test) {
        & $compiler /define:TEST /target:exe /main:Goodnight.Tests "/out:$dest\Goodnight.Tests.exe" @base 'tests\Tests.cs'
        if ($LASTEXITCODE) { throw 'Test build failed.' }
        & "$dest\Goodnight.Tests.exe" "$dest"
        if ($LASTEXITCODE) { throw 'Tests failed.' }
    } elseif ($Preview) {
        & $compiler /define:PREVIEW /target:winexe "/out:$dest\Goodnight.Preview.exe" @base
        if ($LASTEXITCODE) { throw 'Preview build failed.' }
    } else {
        & $compiler /target:winexe "/out:$dest\Goodnight.exe" @base
        if ($LASTEXITCODE) { throw 'Build failed.' }
        Get-Item -LiteralPath "$dest\Goodnight.exe" | Select-Object FullName,Length
    }
} finally {
    Pop-Location
}
