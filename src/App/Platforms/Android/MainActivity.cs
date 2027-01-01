using Android.App;
using Android.Content.PM;
using Android.OS;

namespace ProjectLadder.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (sender, args) =>
        {
            try
            {
                var dir = FilesDir?.AbsolutePath ?? this.ApplicationContext?.FilesDir?.AbsolutePath ?? System.IO.Path.GetTempPath();
                var p = System.IO.Path.Combine(dir, "unhandled-crash.log");
                System.IO.File.WriteAllText(p, args.Exception?.ToString() ?? "unknown");
            }
            catch { }
            args.Handled = true;
            try
            {
                Android.Widget.Toast.MakeText(this, "遇到未处理异常：" + args.Exception?.Message, Android.Widget.ToastLength.Long)?.Show();
            }
            catch { }
        };
        base.OnCreate(savedInstanceState);
    }
}
