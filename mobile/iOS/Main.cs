using BeniCorn.Mobile;
using Foundation;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

namespace BeniCorn.Mobile
{
    [Register("AppDelegate")]
    public class AppDelegate : UIApplicationDelegate
    {
        public override UIWindow? Window { get; set; }

        public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
        {
            var view = new UITextView
            {
                Text = DiagnosticsReport.Create(),
                Editable = false,
                Font = UIFont.SystemFontOfSize(18)
            };
            var controller = new UIViewController { View = view };
            Window = new UIWindow(UIScreen.MainScreen.Bounds) { RootViewController = controller };
            Window.MakeKeyAndVisible();
            return true;
        }
    }
}
