$ErrorActionPreference = 'Stop'

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework

Add-Type -TypeDefinition @"
using System;
using System.Windows.Threading;
public static class DshUiPump2
{
    public static void Run(int ms)
    {
        DispatcherFrame frame = new DispatcherFrame();
        DispatcherTimer timer = new DispatcherTimer();
        timer.Interval = TimeSpan.FromMilliseconds(ms);
        timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
"@ -ReferencedAssemblies (Join-Path $fw 'WPF\WindowsBase.dll')

$root = Split-Path -Parent $PSScriptRoot
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\LightPPT.exe')))

$pres = New-Object LightPPT.PresentationModel
$pres.Width = 960
$pres.Height = 540
$slide = New-Object LightPPT.SlideModel
$e1 = New-Object LightPPT.ElementModel
$e1.Kind = [LightPPT.ElementKind]::Rect
$e1.X = 100
$e1.Y = 100
$e1.W = 120
$e1.H = 80
$e1.Fill = '#38BDF8'
$e1.StrokeWidth = 0
$slide.Elements.Add($e1)
$a1 = New-Object LightPPT.AnimationModel
$a1.TargetElementId = $e1.Id
$a1.Effect = [LightPPT.AnimationEffect]::MotionPath
$a1.Trigger = [LightPPT.AnimationTrigger]::Auto
$a1.DurationMs = 300
$a1.MotionPath = 'M 0 0 L 0.25 0 E'
$a1.MotionPathEditMode = 'relative'
$a1.MotionPathPresetId = 63
$slide.Animations.Add($a1)
$pres.Slides.Add($slide)

$window = New-Object LightPPT.SlideshowWindow -ArgumentList @($pres, 0)
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$type = $window.GetType()
$canvas = $type.GetField('_slideCanvas', $flags).GetValue($window)
$visual = $canvas.GetVisual($e1)
$before = [System.Windows.Controls.Canvas]::GetLeft($visual)
"before=$before"

[DshUiPump2]::Run(500)
$after = [System.Windows.Controls.Canvas]::GetLeft($visual)
$stepRunning = $type.GetField('_stepRunning', $flags).GetValue($window)
"after=$after stepRunning=$stepRunning"
