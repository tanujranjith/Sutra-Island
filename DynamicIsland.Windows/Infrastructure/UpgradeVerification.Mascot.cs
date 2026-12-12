using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Views;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyCompactVoiceMotionAsync(IslandViewModel vm, Action<bool, string> check, string output)
    {
        var voice = new CompactVoiceView { BaseHeight = 56, LevelSource = () => .6f, DataContext = vm };
        var host = new Window
        {
            Content = voice, Width = 318, Height = 80, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, Opacity = 0, ShowActivated = false, ShowInTaskbar = false
        };
        var mascot = (SutraMascotView)voice.FindName("Mascot");
        var answer = (TextBlock)voice.FindName("AnswerText");
        var orbit = (RotateTransform)voice.FindName("OrbitAngle");
        var mascotHost = (FrameworkElement)voice.FindName("MascotHost");
        try
        {
            voice.State = CompactVoiceState.Listening;
            check(!voice.HasLoopMotion && !voice.BarsRunning, "Offscreen voice view defers its ripples and level sampling");
            host.Show();
            await WaitForSutraAsync(() => voice.HasLoopMotion && voice.BarsRunning && mascotHost.Opacity > .99);
            host.Hide();
            check(!voice.HasLoopMotion && !voice.BarsRunning && !mascot.HasEyeMotion, "Hiding a listening orb releases its motion and level timer");
            host.Show();
            await WaitForSutraAsync(() => voice.HasLoopMotion && voice.BarsRunning);
            voice.Transcript = "What's next on my list?";
            voice.State = CompactVoiceState.Thinking;
            check(!voice.BarsRunning && orbit.HasAnimatedProperties, "Thinking replaces the listening bars with a single orbit");
            voice.ReducedMotion = true;
            check(!voice.HasLoopMotion && !orbit.HasAnimatedProperties && !mascot.HasEyeMotion, "Switching to reduced motion stops active voice loops immediately");
            voice.ReducedMotion = false;
            check(voice.HasLoopMotion && orbit.HasAnimatedProperties, "Restoring normal motion resumes the current voice state");
            voice.Answer = "Your next reminder is at 4 PM.";
            voice.State = CompactVoiceState.Answer;
            voice.ReducedMotion = true;
            check(answer.Text == voice.Answer && !voice.HasLoopMotion, "Reducing motion during a typed reply shows the complete answer");
            voice.ReducedMotion = false;
            voice.IsSearching = true;
            voice.IsSearching = false;
            check(answer.Text == voice.Answer && voice.HasLoopMotion, "Search cleanup and re-enabling motion do not restart a finished reply");
            await Task.Delay(390);
            await CaptureSutraAsync(host, output, "compact-voice-answer");
            voice.State = CompactVoiceState.Exit;
            await Task.Delay(90);
            var leavingOpacity = mascotHost.Opacity;
            voice.State = CompactVoiceState.Wake;
            check(leavingOpacity > .1 && Math.Abs(mascotHost.Opacity - leavingOpacity) < .1, $"A new wake reverses a closing mascot from its visible position ({leavingOpacity:F2} to {mascotHost.Opacity:F2})");
            await Task.Delay(240);
            check(mascotHost.Opacity > .99 && voice.BarsRunning, "The recovered wake settles with a visible mascot and live bars");
            voice.State = CompactVoiceState.Idle;
            check(!voice.HasLoopMotion && !voice.BarsRunning && !voice.IsVisible, "Idle voice mode has no running effects");
        }
        finally { host.Close(); }
    }

    private static async Task VerifyMascotMotionAsync(Action<bool,string> check, string output)
    {
        var mascot = new SutraMascotView { Width = 128, Height = 128 };
        var surface = new Border { Padding = new Thickness(20), Background = System.Windows.Media.Brushes.Black, Child = mascot };
        var window = new Window { Width = 168, SizeToContent = SizeToContent.Height, Content = surface, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        async Task Layout() => await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), DispatcherPriority.ApplicationIdle);
        var blink = (ScaleTransform)mascot.FindName("Blink"); var gaze = (TranslateTransform)mascot.FindName("Gaze");
        try
        {
            window.Show(); await Layout();
            check(mascot.HasEyeMotion && mascot.EyeOpenness > .99, "The shared mascot opens with live eye animation and unchanged ribbon artwork");
            await CaptureSutraAsync(window, output, "mascot-eyes-open");
            var clock = (AnimationClock)SutraMascotView.CreateBlinkAnimation().CreateClock(true);
            blink.ApplyAnimationClock(ScaleTransform.ScaleYProperty, clock); clock.Controller!.Pause(); await Layout();
            clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(3.88), TimeSeekOrigin.BeginTime);
            check(mascot.EyeOpenness < .1, "Blink closes the eye layer without scaling or moving the mascot's ribbon");
            await CaptureSutraAsync(window, output, "mascot-eyes-blink");
            clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(4.02), TimeSeekOrigin.BeginTime);
            check(mascot.EyeOpenness > .99, "Blink returns both eyes to their full open shape");
            mascot.State = QRunState.Thinking; await Layout();
            await WaitForSutraAsync(() => Math.Abs(mascot.GazeX - 12) < .01 && Math.Abs(mascot.GazeY + 12) < .01);
            check(mascot.HasEyeMotion, "Thinking moves the mascot's gaze up while retaining its natural blink");
            await CaptureSutraAsync(window, output, "mascot-eyes-thinking");
            mascot.State = QRunState.Listening; await Layout();
            await WaitForSutraAsync(() => Math.Abs(mascot.GazeX) < .01 && Math.Abs(mascot.GazeY + 6) < .01);
            check(mascot.HasEyeMotion, "Listening uses an attentive centered eye expression");
            mascot.Speaking = true; await Layout(); check(gaze.HasAnimatedProperties && mascot.HasEyeMotion, "Voice playback gives the same mascot a subtle speaking expression");
            mascot.ReducedMotion = true; await Layout();
            check(!mascot.HasEyeMotion && !blink.HasAnimatedProperties && !gaze.HasAnimatedProperties && mascot.EyeOpenness == 1 && mascot.GazeX == 0 && mascot.GazeY == 0, "Reduced motion removes all mascot eye clocks and leaves an open neutral face");
            mascot.ReducedMotion = false; await Layout(); window.Hide();
            check(!mascot.HasEyeMotion && !blink.HasAnimatedProperties && !gaze.HasAnimatedProperties, "Hidden mascot surfaces release blinking and gaze animation clocks");
            window.Show(); await Layout(); check(mascot.HasEyeMotion, "Visible mascot resumes its eye expression after being hidden");
            mascot.State = QRunState.Idle; mascot.Speaking = false; mascot.ReducedMotion = true;
            foreach (var size in new[] { 26d, 32d, 40d })
            {
                mascot.Width = mascot.Height = size; await Layout();
                await CaptureSutraAsync(window, output, $"mascot-compact-{size:0}-open");
                var smallClock = (AnimationClock)SutraMascotView.CreateBlinkAnimation().CreateClock(true);
                blink.ApplyAnimationClock(ScaleTransform.ScaleYProperty, smallClock); smallClock.Controller!.Pause(); await Layout();
                smallClock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(3.88), TimeSeekOrigin.BeginTime);
                check(mascot.EyeOpenness < .1, $"Both eye layers close cleanly at the actual {size:0}-pixel icon size");
                await CaptureSutraAsync(window, output, $"mascot-compact-{size:0}-blink");
                smallClock.Controller.Remove(); blink.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            }
        }
        finally { window.Close(); }
        check(!mascot.HasEyeMotion, "Closing the mascot surface stops its eye animation");
    }
}
