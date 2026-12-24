using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>Deletes the account for good, once the password confirms it. Opened from Insights.</summary>
public sealed class DeleteAccountPage : ContentPage
{
    private readonly AuthService _auth;
    private readonly NudgeScheduler _nudges;
    private readonly Entry _password = UI.Field("Your password", Keyboard.Default, password: true);
    private readonly Label _error = UI.Text("", 15, Weight.SemiBold, Theme.DangerText);
    private readonly Button _delete;
    private bool _busy;
    private bool _deleted;

    public DeleteAccountPage(AuthService auth, NudgeScheduler nudges)
    {
        _auth = auth;
        _nudges = nudges;
        _error.IsVisible = false;
        _delete = UI.Primary("Delete my account", Delete, background: Theme.Danger);
        var gone = UI.Stack(6);
        foreach (var item in new[]
        {
            "your sign-in and email address", "your quiz answers, check-ins and \"Was this accurate?\" ratings", "what Salus has learned about your craving windows",
            "your hunger answers and anything kept by GLP-1 mode", "notifications on every device"
        }) gone.Add(UI.Body($"•  {item}"));
        Show(
            UI.Brand(),
            UI.Heading("Delete your account?"),
            UI.Body("This removes your account and everything Salus keeps with it, for good:"),
            gone,
            UI.Body("It can't be undone. You can sign up again later, but you'd start from day one."),
            UI.Stack(8, UI.Text("Enter your password to confirm", 15, Weight.SemiBold), UI.Box(_password)),
            _error,
            _delete,
            UI.Plain("Keep my account", Close));
    }

    private void Show(params View[] views)
    {
        var body = UI.Stack(16, views);
        body.Padding = new Thickness(20, 24, 20, 32);
        body.MaximumWidthRequest = 480;
        Content = new ScrollView { Content = body };
    }

    protected override bool OnBackButtonPressed()
    {
        if (_deleted) Start();
        else Close();
        return true;
    }

    private async void Close()
    {
        if (!_busy && Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
    }

    private async void Start()
    {
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync(false);
        App.Instance.Show<WelcomePage>();
    }

    private async void Delete()
    {
        if (_busy) return;
        if (string.IsNullOrEmpty(_password.Text)) { Problem("Enter your password."); return; }
        _busy = true;
        Problem(null);
        _delete.Text = "Deleting…";
        var error = await _auth.DeleteAccountAsync(_password.Text);
        _busy = false;
        _delete.Text = "Delete my account";
        if (error is not null) { Problem(error); return; }

        _nudges.CancelAll();
        _password.Text = "";
        _deleted = true;
        var heading = UI.Heading("Your account is deleted");
        Show(UI.Brand(), heading, UI.Body("Everything Salus kept about you is gone. Thank you for giving it a try, and take good care of yourself."), UI.Primary("Back to the start", Start));
        heading.SetSemanticFocus();
    }

    private void Problem(string? text)
    {
        _error.Text = text ?? "";
        _error.IsVisible = text is not null;
        if (text is not null) SemanticScreenReader.Announce(text);
    }
}
