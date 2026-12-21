// The app's own screen: the crabs fight here, and from here they can be let
// loose over your other apps. Opening the app again calls them back home.
using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace CrabFight.Droid
{
    [Activity(Name = "io.github.maze006.crabfight.MainActivity", Label = "Crab Fight", MainLauncher = true, Exported = true,
        Icon = "@mipmap/icon", Theme = "@android:style/Theme.Material.NoActionBar", LaunchMode = LaunchMode.SingleTask,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
    public sealed class MainActivity : Activity
    {
        CrabView fight;
        TextView news;
        Button size, learn, pause;
        bool wantsLoose;
        readonly Handler clock = new Handler(Looper.MainLooper);

        protected override void OnCreate(Bundle saved)
        {
            base.OnCreate(saved);
            Arena.Open(this);
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) Window.SetDecorFitsSystemWindows(false);

            var root = new FrameLayout(this);
            root.SetBackgroundColor(Color.Rgb(58, 64, 74));
            fight = new CrabView(this, "app");
            root.AddView(fight, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

            news = new TextView(this) { Gravity = GravityFlags.Center };
            news.SetTextColor(Color.Rgb(0xd0, 0xd6, 0xde));
            news.SetTextSize(ComplexUnitType.Sp, 13);
            root.AddView(news, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));

            var bar = new LinearLayout(this) { Orientation = Orientation.Vertical };
            var first = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            var second = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            first.AddView(Make("Over other apps", Loose));
            first.AddView(Make("New round", Arena.NewRound));
            pause = Make("Pause", () => { Arena.IsPaused = !Arena.IsPaused; Label(); });
            size = Make("Size", () => { Arena.NextSize(); Label(); });
            learn = Make("Learning", () => { Arena.ToggleLearning(); Label(); });
            second.AddView(pause);
            second.AddView(size);
            second.AddView(learn);
            bar.AddView(first);
            bar.AddView(second);
            root.AddView(bar, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom));
            root.SetOnApplyWindowInsetsListener(new BarSpace(news, bar, Resources.DisplayMetrics.Density));

            SetContentView(root);
            Label();
            Read(Intent);
        }

        Button Make(string text, Action act)
        {
            var button = new Button(this) { Text = text };
            button.SetAllCaps(false);
            button.Click += (s, e) => act();
            button.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
            return button;
        }

        void Label()
        {
            pause.Text = Arena.IsPaused ? "Carry on" : "Pause";
            size.Text = "Size: " + Arena.SizeName();
            learn.Text = Arena.IsLearning ? "Learning: on" : "Learning: off";
        }

        // Started with --ez loose true, the crabs go straight over the other apps (for the check on GitHub).
        void Read(Intent intent)
        {
            if (intent != null && intent.GetBooleanExtra("loose", false)) wantsLoose = true;
        }

        protected override void OnNewIntent(Intent intent)
        {
            base.OnNewIntent(intent);
            Intent = intent;
            Read(intent);
        }

        void Loose()
        {
            if (!Android.Provider.Settings.CanDrawOverlays(this))
            {
                wantsLoose = true;
                Toast.MakeText(this, "Allow Crab Fight to display over other apps, then come back.", ToastLength.Long).Show();
                StartActivity(new Intent(Android.Provider.Settings.ActionManageOverlayPermission, Android.Net.Uri.Parse("package:" + PackageName)));
                return;
            }
            Arena.IsPaused = false;
            Arena.Save();
            StartForegroundService(new Intent(this, typeof(CrabService)));
            MoveTaskToBack(true);
        }

        protected override void OnResume()
        {
            base.OnResume();
            if (wantsLoose)
            {
                wantsLoose = false;
                if (Android.Provider.Settings.CanDrawOverlays(this))
                {
                    Loose();
                    return;
                }
            }
            if (CrabService.IsRunning) StopService(new Intent(this, typeof(CrabService))); // back home
            fight.Take();
            Label();
            Tick();
        }

        void Tick()
        {
            news.Text = Arena.News();
            clock.PostDelayed(Tick, 1000);
        }

        protected override void OnPause()
        {
            clock.RemoveCallbacksAndMessages(null);
            Arena.Save();
            base.OnPause();
        }
    }

    // Keeps the words and buttons clear of the status and navigation bars.
    sealed class BarSpace : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        readonly View top, bottom;
        readonly int gap;

        public BarSpace(View top, View bottom, float density)
        {
            this.top = top;
            this.bottom = bottom;
            gap = (int)(8 * density);
        }

        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            int above, below;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                Android.Graphics.Insets bars = insets.GetInsets(WindowInsets.Type.SystemBars());
                above = bars.Top;
                below = bars.Bottom;
            }
            else
            {
                above = insets.SystemWindowInsetTop;
                below = insets.SystemWindowInsetBottom;
            }
            top.SetPadding(gap, above + gap, gap, 0);
            bottom.SetPadding(gap, 0, gap, below + gap);
            return insets;
        }
    }
}
