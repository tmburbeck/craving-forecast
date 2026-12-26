using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>Three short slides that introduce the app before the quiz. Swipe or tap Next.</summary>
public sealed class WelcomePage : ContentPage
{
    private static readonly (string Title, string Body)[] Slides =
    [
        ("Know your cravings before they arrive",
            "For people who are tired of logging what they eat. No food diary, nothing to count. Check in now and then, and Salus learns when cravings tend to show up."),
        ("A gentle heads-up, right on time",
            "Salus watches the clock so you don't have to. Before each craving window you get one idea that fits. If you're hungry, it always says to eat."),
        ("It learns you, privately",
            "Start with a one-minute quiz, then check in when you like. Each check-in makes the forecast more yours, and your details stay coarse or on your phone.")
    ];

    private int _slide;

    public WelcomePage() : this(0) { }

    public WelcomePage(int slide)
    {
        _slide = slide;
        Render();
    }

    private void Go(int slide)
    {
        if (slide < 0 || slide >= Slides.Length) return;
        _slide = slide;
        Render();
    }

    private void Render()
    {
        var top = new Grid { Padding = new Thickness(20, 16, 12, 0) };
        top.Add(UI.Brand());
        var skip = UI.Plain("Skip", App.Instance.Show<AccountPage>);
        skip.HorizontalOptions = LayoutOptions.End;
        top.Add(skip);

        var (title, body) = Slides[_slide];
        var panel = new Border
        {
            HeightRequest = 300,
            Padding = _slide == 0 ? 0 : 24,
            BackgroundColor = _slide == 0 ? Theme.LightAt(13.5).Sky : Theme.Soft,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            Content = _slide switch { 0 => DayArt(), 1 => NudgeArt(), _ => PrivacyArt() }
        };

        var dots = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center };
        for (var i = 0; i < Slides.Length; i++)
            dots.Children.Add(new BoxView { HeightRequest = 8, WidthRequest = i == _slide ? 24 : 8, CornerRadius = 4, Color = i == _slide ? Theme.Leaf : Theme.Chip });
        SemanticProperties.SetDescription(dots, $"Slide {_slide + 1} of {Slides.Length}");

        var last = _slide == Slides.Length - 1;
        var action = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        if (_slide > 0) action.Add(UI.IconButton(Icons.Back, "Previous slide", () => Go(_slide - 1)), 0);
        var next = UI.Primary(last ? "Get started" : "Next", () =>
        {
            if (last) App.Instance.Show<AccountPage>();
            else Go(_slide + 1);
        });
        action.Add(next, _slide > 0 ? 1 : 0);
        if (_slide == 0) Grid.SetColumnSpan(next, 2);

        var account = UI.Plain("I already have an account", () => App.Instance.Show<AccountPage>(page => page.SigningIn = true));
        account.HorizontalOptions = LayoutOptions.Center;
        var links = new HorizontalStackLayout
        {
            Spacing = 12,
            HorizontalOptions = LayoutOptions.Center,
            Children = { UI.WebLink("How does Salus work?", "help", 14), UI.WebLink("Find support", "support", 14) }
        };

        var grid = new Grid { RowSpacing = 0 };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.Add(top, 0, 0);
        grid.Add(new ScrollView
        {
            Content = UI.Stack(28, panel, UI.Stack(10, UI.Heading(title), UI.Body(body)))
        }.WithPadding(new Thickness(20, 20, 20, 0)), 0, 1);
        grid.Add(UI.Stack(14, dots, action, UI.Stack(0, account, links)).WithPadding(new Thickness(20, 12, 20, 8)), 0, 2);

        var left = new SwipeGestureRecognizer { Direction = SwipeDirection.Left };
        left.Swiped += (_, _) => Go(_slide + 1);
        var right = new SwipeGestureRecognizer { Direction = SwipeDirection.Right };
        right.Swiped += (_, _) => Go(_slide - 1);
        grid.GestureRecognizers.Add(left);
        grid.GestureRecognizers.Add(right);
        Content = grid;
    }

    private static View DayArt()
    {
        if (Theme.Look != SalusLook.Ocean)
        {
            var garden = new Grid { Children = { new PaintedGarden(GardenSight.At(13.5, .42) with { Plants = 1 }, plants: true) { Skyline = 112, Bed = 0 } } };
            SemanticProperties.SetDescription(garden, "Hills and olive trees in the light of early afternoon");
            return garden;
        }
        var land = new LandscapeView(DayLandscape.Example, 13.5);
        SemanticProperties.SetDescription(land, "A day drawn as hills, rising in the afternoon and again in the evening");
        return land;
    }

    private static View NudgeArt()
    {
        var header = new Grid();
        header.Add(UI.Text("Salus", 14, Weight.SemiBold));
        header.Add(UI.Text("2:30 PM", 13, Weight.Regular, Theme.Muted).Also(l => l.HorizontalOptions = LayoutOptions.End));
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var icon = UI.Logo(38);
        icon.VerticalOptions = LayoutOptions.Start;
        row.Add(icon, 0);
        row.Add(UI.Stack(2, header,
            UI.Text("Afternoon slump in 30 minutes", 16, Weight.SemiBold),
            UI.Text("If you're hungry, eat. One idea: yogurt with berries.", 14, Weight.Regular, Theme.Body)), 1);
        var notification = UI.Card(row, outline: false, radius: 22, padding: new Thickness(16));
        var behind = UI.Card(UI.Text("How was today? A few taps, or skip it.", 14, Weight.Regular, Theme.Body), outline: false, radius: 22, padding: new Thickness(16));
        behind.Opacity = 0.75;
        behind.Margin = new Thickness(14, 0);
        var stack = UI.Stack(10, notification, behind);
        stack.VerticalOptions = LayoutOptions.Center;
        return stack;
    }

    private static View PrivacyArt()
    {
        static View Row(string icon, string text)
        {
            var g = new Grid { ColumnSpacing = 12 };
            g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            g.Add(UI.Icon(icon, Theme.Link, 20), 0);
            g.Add(UI.Text(text, 16, Weight.SemiBold).Also(l => l.VerticalOptions = LayoutOptions.Center), 1);
            return UI.Card(g, outline: false, radius: 22, padding: new Thickness(16, 14));
        }
        var stack = UI.Stack(10,
            Row(Icons.Moon, "Sleep saved in a word or two, never hours"),
            Row(Icons.Calendar, "Calendar details stay on your phone"),
            Row(Icons.Check, "Nothing to catch up on if you miss a day"));
        stack.VerticalOptions = LayoutOptions.Center;
        return stack;
    }
}

internal static class ViewExtensions
{
    public static T Also<T>(this T view, Action<T> configure) { configure(view); return view; }

    public static T WithPadding<T>(this T view, Thickness padding) where T : View
    {
        switch (view)
        {
            case Layout l: l.Padding = padding; break;
            case ScrollView s: s.Padding = padding; break;
            case Border b: b.Padding = padding; break;
            default: view.Margin = padding; break;
        }
        return view;
    }
}
