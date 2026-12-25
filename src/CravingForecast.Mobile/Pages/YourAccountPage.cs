using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>Downloads everything Salus keeps about someone, and changes their password. Opened from Insights.</summary>
public sealed class YourAccountPage : ContentPage
{
    private const string Unreachable = "Couldn't reach Salus. Check your connection and try again.";

    private readonly ApiClient _api;
    private readonly AuthService _auth;
    private readonly Entry _current = UI.Field(AccountText.Current, Keyboard.Default, password: true);
    private readonly Entry _new = UI.Field(AccountText.New, Keyboard.Default, password: true);
    private readonly Label _dataProblem = Problem(), _problem = Problem();
    private readonly Label _saved = UI.Text(AccountText.Saved, 16, Weight.SemiBold);
    private readonly Button _download, _save;
    private bool _busy;

    public YourAccountPage(ApiClient api, AuthService auth)
    {
        _api = api;
        _auth = auth;
        _saved.IsVisible = false;
        _download = UI.Primary(AccountText.Download, Download);
        _save = UI.Primary(AccountText.Save, Save);
        var page = UI.Stack(20,
            UI.IconButton(Icons.Close, "Close", Close).Also(b => b.HorizontalOptions = LayoutOptions.Start),
            UI.Heading(AccountText.Title),
            UI.Card(UI.Stack(12, UI.Title(AccountText.DataTitle), UI.Body(AccountText.DataLead), UI.Body(AccountText.DataCare, 14), _dataProblem, _download), outline: false, padding: 22),
            UI.Card(UI.Stack(14, UI.Title(AccountText.PasswordTitle), UI.Body(AccountText.PasswordLead),
                UI.Stack(8, UI.Text(AccountText.Current, 15, Weight.SemiBold), UI.Box(_current)),
                UI.Stack(8, UI.Text(AccountText.New, 15, Weight.SemiBold), UI.Box(_new), UI.Body(AccountText.Hint, 14)),
                _problem, _saved, _save), outline: false, padding: 22));
        page.Padding = new Thickness(20, 16, 20, 32);
        page.MaximumWidthRequest = 600;
        Content = new ScrollView { Content = page };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        SystemBars.UseDarkText(true);
    }

    private static Label Problem() => UI.Text("", 15, Weight.SemiBold, Theme.DangerText).Also(l => l.IsVisible = false);

    private static void Say(Label problem, string? text)
    {
        problem.Text = text ?? "";
        problem.IsVisible = text is not null;
        if (text is not null) SemanticScreenReader.Announce(text);
    }

    private async void Close()
    {
        if (!_busy && Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
    }

    /// <summary>Hands the file to the phone's share sheet, where it can be saved or sent.</summary>
    private async void Download()
    {
        if (_busy) return;
        _busy = true;
        Say(_dataProblem, null);
        _download.Text = "Getting your data…";
        try
        {
            var path = Path.Combine(DataFile.Fresh(), $"salus-data-{DateTime.Now:yyyy-MM-dd}.json");
            await File.WriteAllBytesAsync(path, await _api.ExportAsync());
            var at = _download.Bounds; // an iPad points its share sheet at something
            await Share.Default.RequestAsync(new ShareFileRequest(AccountText.DataTitle, new ShareFile(path, "application/json"))
            {
                PresentationSourceBounds = DeviceInfo.Idiom == DeviceIdiom.Tablet ? new Rect(at.X, at.Y, at.Width, at.Height) : Rect.Zero
            });
        }
        catch (Exception) { Say(_dataProblem, Unreachable); }
        finally
        {
            _busy = false;
            _download.Text = AccountText.Download;
        }
    }

    private async void Save()
    {
        if (_busy) return;
        _saved.IsVisible = false;
        var (current, next) = (_current.Text ?? "", _new.Text ?? "");
        Say(_problem, current.Length == 0 ? AccountText.NeedCurrent : next.Length < AccountText.Shortest ? AccountText.TooShort : null);
        if (_problem.IsVisible) return;
        _busy = true;
        _save.Text = "Saving…";
        try
        {
            // The email is needed afterwards: a new password ends the old sign-in, so the app signs in again with the new one.
            var email = (await _api.GetMeAsync()).Email;
            Say(_problem, await _auth.ChangePasswordAsync(email, current, next));
            if (!_problem.IsVisible)
            {
                _current.Text = _new.Text = "";
                _saved.IsVisible = true;
                SemanticScreenReader.Announce(AccountText.Saved);
            }
        }
        catch (Exception) { Say(_problem, Unreachable); }
        finally
        {
            _busy = false;
            _save.Text = AccountText.Save;
        }
    }
}

/// <summary>Where a downloaded copy waits while it's being shared. It doesn't outlive the next one or a sign-out.</summary>
internal static class DataFile
{
    private static string Folder => Path.Combine(FileSystem.CacheDirectory, "your-data");

    public static string Fresh()
    {
        Forget();
        return Directory.CreateDirectory(Folder).FullName;
    }

    public static void Forget()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true); }
        catch (IOException) { /* still being read by the app it was shared with */ }
    }
}
