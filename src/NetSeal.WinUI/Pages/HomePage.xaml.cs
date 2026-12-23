using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NetSeal.WinUI.Controls;
using System;
using System.Diagnostics;
using System.IO;
using Windows.System;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace NetSeal.WinUI.Pages;
/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class HomePage : Page
{
    public HomePage()
    {
        InitializeComponent();
    }

    private void GoToStatusPageButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        App.Current.MainPage?.Navigate("status");
    }

    private async void ModifyCredentialsButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var credentialsEnterView = new CredentialsEnterView();
        var dialog = new ContentDialog
        {
            XamlRoot = this.XamlRoot,
            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style,
            RequestedTheme = this.ActualTheme,
            PrimaryButtonText = "确定",
            SecondaryButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            Title = "更改网络凭据",
            Content = credentialsEnterView,
        };

        dialog.PrimaryButtonClick += async (s, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                try
                {
                    await credentialsEnterView.ViewModel.CommitCommand.ExecuteAsync(null);
                }
                catch
                {
                    e.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private void OpenLogFolderButton_Click(object sender, RoutedEventArgs e)
    {
        string logPath = @"C:\ProgramData\NetSeal\logs";

        try
        {
            if (Directory.Exists(logPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = logPath,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"打开日志文件夹失败: {ex.Message}");
        }
    }

    private async void OpenProjectDocumentButton_Click(object sender, RoutedEventArgs e)
    {
        Uri repoUri = new Uri("https://blog.staticvoid.top/posts/about-netseal/");
        await Launcher.LaunchUriAsync(repoUri);
    }
}
