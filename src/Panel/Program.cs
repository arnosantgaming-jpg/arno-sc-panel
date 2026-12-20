using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace ArnoSc.Panel;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // One panel per user: a second start just exits.
        Directory.CreateDirectory(Settings.Folder);
        FileStream instance;
        try
        {
            instance = new FileStream(Path.Combine(Settings.Folder, "panel.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            Console.Error.WriteLine("Arno's SC Panel is already running.");
            return 0;
        }

        using (instance)
            // Drawn on the CPU, as in the A2 toolkit: sharing the NVIDIA driver with a running game crashes inside it.
            return AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] }).With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] }).StartWithClassicDesktopLifetime(args);
    }
}

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => TextOptions.SetTextRenderingMode(window, TextRenderingMode.Antialias));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Settings.Load();
            var bindings = new Bindings(settings.Binds, settings.BindsFile);
            var presser = new Presser(Keyboard.Open());
            var ships = new ShipWatch(bindings.File, settings, action => Avalonia.Threading.Dispatcher.UIThread.Post(action));
            var telemetry = new Telemetry(settings, () => bindings.File is { } file && File.Exists(file) ? file : Bindings.Find());
            var phone = new PhoneBoard(settings, bindings, presser, ships, telemetry);
            if (settings.PhoneOn)
                phone.Start();
            desktop.MainWindow = new MainWindow(settings, bindings, presser, phone, ships, telemetry);
            desktop.Exit += (_, _) =>
            {
                phone.Stop();
                presser.Dispose();
                ships.Dispose();
                telemetry.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
