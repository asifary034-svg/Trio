param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'),[switch]$Test,[switch]$Real)
$ErrorActionPreference = 'Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
$wpf=Join-Path $fx 'WPF'
[void][IO.Directory]::CreateDirectory($OutDir)
$OutDir=(Resolve-Path -LiteralPath $OutDir).Path
$common=@('/nologo','/langversion:5','/codepage:65001','/optimize+','/r:System.Web.Extensions.dll')
$ui=@("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll",'/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',"/resource:$PSScriptRoot\UI.xaml,UI.xaml","/win32icon:$PSScriptRoot\Trio.ico")
$src=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object {$_.FullName})
& $csc @common @ui /target:winexe "/out:$OutDir\Trio.exe" @src
if ($LASTEXITCODE) { throw 'Build failed' }
if (!$Test) { return }
$unit=Join-Path $PSScriptRoot 'tests'
$plans=@('FakeCodex','ProtocolTests','BrowserChoiceTests','AllowanceTests','WidgetPlacementTests','ViewTests','QuizTests','ProbeStub','ProbeTests')
if ($Real) { $plans+='ConcurrentTests' }
foreach ($suite in $plans) {
    if ($suite -eq 'ViewTests') {
        & $csc @common @ui /target:exe "/out:$OutDir\ViewTests.exe" /main:SlotDesk.ViewTests @src "$unit\ViewTests.cs" "$unit\WidgetTests.cs"
    } elseif ($suite -eq 'WidgetPlacementTests') {
        & $csc @common @ui /target:exe "/out:$OutDir\WidgetPlacementTests.exe" "$PSScriptRoot\WidgetPlacement.cs" "$unit\WidgetPlacementTests.cs"
    } elseif ($suite -eq 'QuizTests') {
        & $csc @common /target:exe "/out:$OutDir\QuizTests.exe" "$PSScriptRoot\QualityQuiz.cs" "$unit\QuizTests.cs"
    } elseif ($suite -eq 'ProbeStub') {
        & $csc @common /target:exe "/out:$OutDir\ProbeStub.exe" "$unit\ProbeStub.cs"
    } elseif ($suite -eq 'ProbeTests') {
        & $csc @common /target:exe "/out:$OutDir\ProbeTests.exe" "$PSScriptRoot\Launcher.cs" "$PSScriptRoot\Account.cs" "$PSScriptRoot\Probe.cs" "$unit\ProbeTests.cs"
    } else {
        & $csc @common /target:exe "/out:$OutDir\$suite.exe" "$PSScriptRoot\Launcher.cs" "$PSScriptRoot\Account.cs" "$PSScriptRoot\BrowserChoice.cs" "$PSScriptRoot\Allowance.cs" "$unit\$suite.cs"
    }
    if ($LASTEXITCODE) { throw "Compilation failed - $suite" }
}
$opts=@("$OutDir\FakeCodex.exe",$OutDir)
if ($Real) { $opts+='--real' }
& "$OutDir\ProtocolTests.exe" @opts
if ($LASTEXITCODE) { throw 'Protocol tests failed' }
& "$OutDir\BrowserChoiceTests.exe" $OutDir
if ($LASTEXITCODE) { throw 'Browser profile tests failed' }
& "$OutDir\WidgetPlacementTests.exe" $OutDir
if ($LASTEXITCODE) { throw 'Floating window position tests failed' }
& "$OutDir\AllowanceTests.exe"
if ($LASTEXITCODE) { throw 'Allowance tests failed' }
& "$OutDir\QuizTests.exe"
if ($LASTEXITCODE) { throw 'Quiz tests failed' }
& "$OutDir\ProbeTests.exe" "$OutDir\ProbeStub.exe" (Join-Path $OutDir ("probe-"+[guid]::NewGuid().ToString('N')))
if ($LASTEXITCODE) { throw 'Probe tests failed' }
& "$OutDir\ViewTests.exe" $OutDir
if ($LASTEXITCODE) { throw 'Layout tests failed' }
if ($Real) {
    & "$OutDir\ConcurrentTests.exe" $OutDir
    if ($LASTEXITCODE) { throw 'Concurrent tests failed' }
}
