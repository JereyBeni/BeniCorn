using Android.App;
using Android.OS;
using Android.Widget;

namespace BeniCorn.Mobile;

[Activity(Label = "BeniCorn", MainLauncher = true)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var text = new TextView(this) { Text = DiagnosticsReport.Create(), TextSize = 18 };
        text.SetPadding(48, 96, 48, 48);
        SetContentView(text);
    }
}
