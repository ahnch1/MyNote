using Android.Content.PM;

namespace MyNote.Android;

[Activity(Label = "@string/app_name", MainLauncher = true,
    ScreenOrientation = ScreenOrientation.Portrait,
    HardwareAccelerated = true)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(new PageCanvasView(this));
    }
}
