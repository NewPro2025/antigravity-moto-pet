$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$fxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$outExe = Join-Path $root "AntigravityMotoPet.exe"

Write-Host "Compiling AntigravityMotoPet.exe..." -ForegroundColor Cyan

& $csc `
    /nologo `
    /codepage:65001 `
    /target:winexe `
    /optimize+ `
    /platform:anycpu `
    /win32manifest:"$root\app.manifest" `
    /out:"$outExe" `
    /resource:"$root\assets\moto_53.png,moto_53.png" `
    /resource:"$root\assets\moto_53_wheel_rear.png,moto_53_wheel_rear.png" `
    /resource:"$root\assets\moto_53_wheel_front.png,moto_53_wheel_front.png" `
    /resource:"$root\assets\moto_yamaha_r1.png,moto_yamaha_r1.png" `
    /resource:"$root\assets\moto_yamaha_r1_wheel_rear.png,moto_yamaha_r1_wheel_rear.png" `
    /resource:"$root\assets\moto_yamaha_r1_wheel_front.png,moto_yamaha_r1_wheel_front.png" `
    /resource:"$root\assets\cr7_stance.png,cr7_stance.png" `
    /resource:"$root\assets\cr7_run.png,cr7_run.png" `
    /resource:"$root\assets\cr7_kick.png,cr7_kick.png" `
    /resource:"$root\assets\cr7_joy_run.png,cr7_joy_run.png" `
    /resource:"$root\assets\cr7_jump_spin.png,cr7_jump_spin.png" `
    /resource:"$root\assets\cr7_siuuu.png,cr7_siuuu.png" `
    /resource:"$root\assets\degea_ready.png,degea_ready.png" `
    /resource:"$root\assets\degea_dive.png,degea_dive.png" `
    /resource:"$root\assets\wall_d1.png,wall_d1.png" `
    /resource:"$root\assets\wall_d2.png,wall_d2.png" `
    /resource:"$root\assets\wall_d3.png,wall_d3.png" `
    /resource:"$root\assets\wall_d4.png,wall_d4.png" `
    /r:"$wpfDir\PresentationFramework.dll" `
    /r:"$wpfDir\PresentationCore.dll" `
    /r:"$wpfDir\WindowsBase.dll" `
    /r:"$wpfDir\UIAutomationClient.dll" `
    /r:"$wpfDir\UIAutomationTypes.dll" `
    /r:"$fxDir\System.Xaml.dll" `
    /r:"$fxDir\System.Windows.Forms.dll" `
    /r:"$fxDir\System.Drawing.dll" `
    /r:"$fxDir\System.Runtime.Serialization.dll" `
    "$root\src\Models.cs" `
    "$root\src\TrackGeometry.cs" `
    "$root\src\WindowTracker.cs" `
    "$root\src\MotoRenderer.cs" `
    "$root\src\SoccerPetEngine.cs" `
    "$root\src\ControlPanelWindow.cs" `
    "$root\src\OverlayWindow.cs" `
    "$root\src\Program.cs"

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outExe" -ForegroundColor Green
