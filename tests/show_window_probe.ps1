$ErrorActionPreference = 'Stop'

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework

Add-Type -TypeDefinition @"
using System;
using System.Windows.Threading;
public static class DshUiPump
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
$e1.X = 80
$e1.Y = 80
$e1.W = 200
$e1.H = 100
$e1.Fill = '#38BDF8'
$e1.StrokeWidth = 0
$slide.Elements.Add($e1)

$e2 = New-Object LightPPT.ElementModel
$e2.Kind = [LightPPT.ElementKind]::Rect
$e2.X = 400
$e2.Y = 220
$e2.W = 180
$e2.H = 90
$e2.Fill = '#F472B6'
$e2.StrokeWidth = 0
$slide.Elements.Add($e2)

$a1 = New-Object LightPPT.AnimationModel
$a1.TargetElementId = $e1.Id
$a1.Effect = [LightPPT.AnimationEffect]::FadeIn
$a1.Trigger = [LightPPT.AnimationTrigger]::Auto
$a1.DurationMs = 500
$slide.Animations.Add($a1)

$a2 = New-Object LightPPT.AnimationModel
$a2.TargetElementId = $e1.Id
$a2.Effect = [LightPPT.AnimationEffect]::Pulse
$a2.Trigger = [LightPPT.AnimationTrigger]::WithPrevious
$a2.DurationMs = 500
$slide.Animations.Add($a2)

$a3 = New-Object LightPPT.AnimationModel
$a3.TargetElementId = $e2.Id
$a3.Effect = [LightPPT.AnimationEffect]::FadeIn
$a3.Trigger = [LightPPT.AnimationTrigger]::Auto
$a3.DurationMs = 200
$slide.Animations.Add($a3)

$slide.TransitionEffect = 'fade'
$slide.TransitionDurationMs = 300
$pres.Slides.Add($slide)

$window = New-Object LightPPT.SlideshowWindow -ArgumentList @($pres, 0)

$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$type = $window.GetType()
$steps = $type.GetField('_showSteps', $flags).GetValue($window)
$step0 = $steps[0]
$step0Type = $step0.GetType()
$beats = $step0Type.GetField('Beats', $flags).GetValue($step0)
"steps=$($steps.Count) step0Click=$($step0Type.GetField('StartOnClick',$flags).GetValue($step0)) beats=$($beats.Count)"
"beat0 animations=$($beats[0].Animations.Count) beat1 animations=$($beats[1].Animations.Count)"
"after-construct transitionRunning=$($type.GetField('_transitionRunning',$flags).GetValue($window)) stepRunning=$($type.GetField('_stepRunning',$flags).GetValue($window))"

[DshUiPump]::Run(100)
"after-100ms transitionRunning=$($type.GetField('_transitionRunning',$flags).GetValue($window)) stepRunning=$($type.GetField('_stepRunning',$flags).GetValue($window))"

[DshUiPump]::Run(300)
"after-400ms transitionRunning=$($type.GetField('_transitionRunning',$flags).GetValue($window)) stepRunning=$($type.GetField('_stepRunning',$flags).GetValue($window)) stepIndex=$($type.GetField('_stepIndex',$flags).GetValue($window))"

[DshUiPump]::Run(900)
"after-1300ms transitionRunning=$($type.GetField('_transitionRunning',$flags).GetValue($window)) stepRunning=$($type.GetField('_stepRunning',$flags).GetValue($window)) stepIndex=$($type.GetField('_stepIndex',$flags).GetValue($window))"
