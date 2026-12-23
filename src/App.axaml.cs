using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

using AnimeNotepad.Services;
using AnimeNotepad.Views.Main;
using AnimeNotepad.Views.Splash;

namespace AnimeNotepad;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        LogService.Info("Application", $"Inicio de AnimeNotepad {Verzion.Texto}");

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new SplashScreen();

            if (this.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            {
                activatable.Activated += async (_, args) =>
                {
                    if (args is FileActivatedEventArgs fileArgs && fileArgs.Files.Count > 0)
                    {
                        string? path = fileArgs.Files[0].TryGetLocalPath();
                        if (string.IsNullOrWhiteSpace(path)) return;

                        if (desktop.MainWindow is MainWindow mainWindow)
                        {
                            await mainWindow.OpenExternalFileAsync(path);
                            mainWindow.Activate();
                        }
                        else
                        {
                            Program.SetInitialFilePath(path);
                        }
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}