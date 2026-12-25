using System.Globalization;
using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using Microsoft.Maui.Controls.Shapes;
using ShapePath = Microsoft.Maui.Controls.Shapes.Path;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The Salus colors, with the same names and values as the web app's wwwroot/css/theme.css. Change them together.
/// Screens and artwork only use these names, so another theme would be another set of values.
/// </summary>
public static class Theme
{
    // Paper
    public static readonly Color Page = Color.FromArgb("#EFE9DB");
    public static readonly Color Card = Color.FromArgb("#FBF8F0");
    public static readonly Color Sage = Color.FromArgb("#C9C99B");
    public static readonly Color Chip = Color.FromArgb("#DCD8BF");
    public static readonly Color Soft = Color.FromArgb("#E2E0C8");
    public static readonly Color Border = Color.FromArgb("#D6CFB9");
    public static readonly Color Outline = Color.FromArgb("#858167");

    // Words
    public static readonly Color Ink = Color.FromArgb("#26291F");
    public static readonly Color Body = Color.FromArgb("#4B4C38");
    public static readonly Color Muted = Color.FromArgb("#5C5B45");
    public static readonly Color Link = Color.FromArgb("#3F4F2E");
    public static readonly Color OnDark = Color.FromArgb("#EFE9DB");
    public static readonly Color OnDarkMuted = Color.FromArgb("#D3D3BC");

    // Things to press
    public static readonly Color Leaf = Color.FromArgb("#4A5D34");
    public static readonly Color OnLeaf = Color.FromArgb("#FFFFFF");
    public static readonly Color NightLeaf = Color.FromArgb("#2F3B29");
    public static readonly Color NightLeafRaised = Color.FromArgb("#3E4C36");
    public static readonly Color Disabled = Color.FromArgb("#A19F86");

    // Calm, some pull, craving window
    public static readonly Color Calm = Color.FromArgb("#A9B47A");
    public static readonly Color Watch = Color.FromArgb("#C8A05A");
    public static readonly Color Danger = Color.FromArgb("#7E4356");
    public static readonly Color WatchText = Color.FromArgb("#6F5216");
    public static readonly Color DangerText = Color.FromArgb("#7E4356");

    // The craving flower, from bud to full bloom: its middle, its color and its tip
    public static readonly (Color Deep, Color Main, Color Tip) Bud = Petal("#7D8A4C", "#A3AE6C", "#C3C98F");
    public static readonly (Color Deep, Color Main, Color Tip) Half = Petal("#B98F45", "#CFAA68", "#E2C58C");
    public static readonly (Color Deep, Color Main, Color Tip) Late = Petal("#644422", "#8E6839", "#BB965C");
    public static readonly (Color Deep, Color Main, Color Tip) Full = Petal("#542A3B", "#7E4356", "#A3687B");
    public static readonly Color FlowerHeart = Color.FromArgb("#8A6A2C");
    public static readonly Color Pollen = Color.FromArgb("#E8C777");

    // The breathing wave
    public static readonly Color WaveSky = Color.FromArgb("#E0E1D3");
    public static readonly Color WaveGlow = Color.FromArgb("#EBD3A0");
    public static readonly Color Wave1 = Color.FromArgb("#B7C0AA");
    public static readonly Color Wave2 = Color.FromArgb("#7B8C74");
    public static readonly Color Wave3 = Color.FromArgb("#2F4038");
    public static readonly Color WaveDeep = Color.FromArgb("#101A16");
    public static readonly Color WaveLine = Color.FromArgb("#FBF8F0");

    // The sleep dot. A word always sits beside it, and none of these is red.
    public static Color Sleep(SleepQuality sleep) => sleep switch
    {
        SleepQuality.Good => Color.FromArgb("#7F9A4A"),
        SleepQuality.Ok => Color.FromArgb("#D6A743"),
        _ => Color.FromArgb("#A5652C")
    };

    // Plants and soil
    public static readonly Color Stem = Color.FromArgb("#3F4F2E");
    public static readonly Color Leaf1 = Color.FromArgb("#56693A");
    public static readonly Color Leaf2 = Color.FromArgb("#8C9A58");
    public static readonly Color Leaf3 = Color.FromArgb("#6E8048");
    public static readonly Color BloomHeart = Color.FromArgb("#E2BE6A");
    public static readonly Color Sunlit = Color.FromArgb("#F4EBC8");
    public static readonly Color Shade = Color.FromArgb("#1E2413");
    public static readonly Color Root = Color.FromArgb("#B89A78");
    public static readonly Color SoilLine = Color.FromArgb("#D8C3A0");
    public static readonly Color SoilShade = Color.FromArgb("#1D130C");

    // Vesta: her plinth, and the flame while she writes
    public static readonly Color Stone = Color.FromArgb("#C4B796");
    public static readonly Color StoneLight = Color.FromArgb("#D9CFB2");
    public static readonly Color StoneShade = Color.FromArgb("#A3966F");
    public static readonly Color Flame = Color.FromArgb("#D08F3C");
    public static readonly Color FlameHeart = Color.FromArgb("#F1DDA6");

    // The light changes with the hour being looked at
    private static readonly Light Dawn = new("#EBDCC6", "#26291F", "#CFC3A8", "#8F9E6C", "#B8923F", "#5A4231", "#D08F3C", "#66783F", "#9BA65C", "#F4EBC8", "#8A4B5C");
    private static readonly Light Day = new("#DDE2D6", "#26291F", "#B9C2A8", "#7F9160", "#C8A05A", "#4F3828", "#DDA63A", "#4E612F", "#A3AC62", "#F4EBC8", "#8A4B5C");
    private static readonly Light Dusk = new("#DDBB90", "#26291F", "#B8977A", "#5F7048", "#7A4653", "#423025", "#B0602C", "#3E5028", "#86934F", "#F4EBC8", "#8A4B5C");
    private static readonly Light Night = new("#1F2729", "#EFE9DB", "#2C3A3A", "#34452F", "#75697E", "#2A231E", "#EFE3BF", "#4E6140", "#6B7C4C", "#A8A7B0", "#CDBFCB");

    private static (Color, Color, Color) Petal(string deep, string main, string tip) => (Color.FromArgb(deep), Color.FromArgb(main), Color.FromArgb(tip));

    public static Light LightAt(double hour) => DayLandscape.LightAt(hour) switch
    {
        DayLight.Dawn => Dawn,
        DayLight.Day => Day,
        DayLight.Dusk => Dusk,
        _ => Night
    };
}

/// <summary>The colors of the land at one time of day.</summary>
public sealed record Light(Color Sky, Color SkyInk, Color FarHill, Color HillLow, Color HillHigh, Color Soil, Color Sun, Color Plant1, Color Plant2, Color Contour, Color Bloom)
{
    public Light(string sky, string skyInk, string farHill, string hillLow, string hillHigh, string soil, string sun, string plant1, string plant2, string contour, string bloom)
        : this(Color.FromArgb(sky), Color.FromArgb(skyInk), Color.FromArgb(farHill), Color.FromArgb(hillLow), Color.FromArgb(hillHigh),
            Color.FromArgb(soil), Color.FromArgb(sun), Color.FromArgb(plant1), Color.FromArgb(plant2), Color.FromArgb(contour), Color.FromArgb(bloom)) { }
}

public enum Weight { Regular, SemiBold, Bold }

/// <summary>Stroke icons on a 24-unit grid, drawn as MAUI paths.</summary>
public static class Icons
{
    public const string Sprout = "M12 21V11 M12 11C12 7 9 4 4 4c0 4 3 7 8 7z M12 14c0-3 2.5-6 7-6 0 3.5-2.5 6-7 6z";
    public const string Close = "M6 6l12 12 M18 6 6 18";
    public const string Back = "M15 18l-6-6 6-6";
    public const string Check = "M20 6 9 17l-5-5";
    public const string Down = "M6 9l6 6 6-6";
    public const string Moon = "M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z";
    public const string Calendar = "M5 5h14a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2H5a2 2 0 0 1 -2 -2V7a2 2 0 0 1 2 -2z M16 3v4 M8 3v4 M3 11h18";
}

/// <summary>Small helpers so pages read as layout, not property soup.</summary>
internal static class UI
{
    public const string HeadingFont = "Newsreader";

    public static string Font(Weight w) => w switch
    {
        Weight.SemiBold => "InstrumentSansSemiBold",
        Weight.Bold => "InstrumentSansBold",
        _ => "InstrumentSans"
    };

    public static Label Text(string text, double size = 15, Weight weight = Weight.Regular, Color? color = null) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = Font(weight),
        TextColor = color ?? Theme.Ink,
        LineBreakMode = LineBreakMode.WordWrap
    };

    public static Label Heading(string text, double size = 34)
    {
        var heading = Text(text, size);
        heading.FontFamily = HeadingFont;
        heading.CharacterSpacing = size * -0.02;
        heading.LineHeight = 1.1;
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        return heading;
    }

    /// <summary>The title of a card.</summary>
    public static Label Title(string text)
    {
        var title = Text(text, 19, Weight.SemiBold);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        return title;
    }

    /// <summary>A paragraph.</summary>
    public static Label Body(string text, double size = 16)
    {
        var body = Text(text, size, Weight.Regular, Theme.Body);
        body.LineHeight = 1.15;
        return body;
    }

    public static Label Caps(string text) => Text(text.ToUpperInvariant(), 13, Weight.Bold, Theme.Muted);

    public static VerticalStackLayout Stack(double spacing, params View[] views)
    {
        var s = new VerticalStackLayout { Spacing = spacing };
        foreach (var v in views) s.Children.Add(v);
        return s;
    }

    public static Border Card(View content, Color? background = null, bool outline = true, double radius = 28, Thickness? padding = null) => new()
    {
        Content = content,
        Padding = padding ?? new Thickness(18),
        BackgroundColor = background ?? Theme.Card,
        Stroke = outline ? Theme.Border : Colors.Transparent,
        StrokeThickness = outline ? 1 : 0,
        StrokeShape = new RoundRectangle { CornerRadius = radius }
    };

    public static ShapePath Icon(string data, Color color, double size = 22, double stroke = 2) => new()
    {
        Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
        Stroke = new SolidColorBrush(color),
        StrokeThickness = stroke,
        StrokeLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        Aspect = Stretch.Uniform,
        WidthRequest = size,
        HeightRequest = size,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center
    };

    /// <summary>A rounded square holding an icon.</summary>
    public static Border Tile(string icon, Color background, Color foreground, double size, double radius, double iconSize, double stroke = 2) => new()
    {
        WidthRequest = size,
        HeightRequest = size,
        BackgroundColor = background,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = radius },
        Content = Icon(icon, foreground, iconSize, stroke)
    };

    /// <summary>The sprout on its uneven leaf-green pebble. The same shape as the web app's logo.</summary>
    public static Grid Logo(double size)
    {
        // An ellipse arc through each corner, so no two corners match.
        string N(double share) => (share * size).ToString("0.##", CultureInfo.InvariantCulture);
        var pebble = $"M0 {N(.54)}A{N(.48)} {N(.54)} 0 0 1 {N(.48)} 0A{N(.52)} {N(.48)} 0 0 1 {N(1)} {N(.48)}A{N(.46)} {N(.52)} 0 0 1 {N(.54)} {N(1)}A{N(.54)} {N(.46)} 0 0 1 0 {N(.54)}Z";
        return new Grid
        {
            WidthRequest = size,
            HeightRequest = size,
            Children =
            {
                new ShapePath { Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(pebble)!, Fill = new SolidColorBrush(Theme.Leaf), StrokeThickness = 0 },
                Icon(Icons.Sprout, Theme.OnDark, size * .43, size >= 60 ? size * .04 : 1.5)
            }
        };
    }

    /// <summary>A few ideas or signs, one to a line, wrapping beside their dots.</summary>
    public static View List(IEnumerable<string> items, double size = 16)
    {
        var list = Stack(6);
        foreach (var item in items)
        {
            var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            var dot = Body("•", size);
            AutomationProperties.SetIsInAccessibleTree(dot, false);
            row.Add(dot, 0);
            row.Add(Body(item, size), 1);
            list.Children.Add(row);
        }
        return list;
    }

    /// <summary>The logo and name at the top of signed-out screens.</summary>
    public static View Brand()
    {
        var name = Heading("Salus", 25);
        SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.None);
        name.VerticalOptions = LayoutOptions.Center;
        return new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { Logo(30), name } };
    }

    /// <summary>A link to a page of the web app. Nothing about the person goes with it.</summary>
    public static Button WebLink(string text, string page, double size = 16, Color? color = null)
    {
        var link = Plain(text, async () =>
        {
            var address = new Uri(new Uri(ApiConfig.BaseUrl), page);
            try { await Launcher.OpenAsync(address); }
            catch (Exception) { await Alert("Couldn't open the page", $"You can find it at {address}"); }
        }, color ?? Theme.Muted);
        link.FontSize = size;
        link.HorizontalOptions = LayoutOptions.Center;
        return link;
    }

    public static Button Pill(string text, bool selected, Action onTap)
    {
        var b = new Button
        {
            Text = text,
            FontSize = 14,
            FontFamily = Font(Weight.SemiBold),
            CornerRadius = 22,
            Padding = new Thickness(16, 0),
            Margin = new Thickness(0, 0, 8, 8),
            MinimumHeightRequest = 44,
            BorderWidth = 1,
            BorderColor = selected ? Theme.NightLeaf : Theme.Outline,
            BackgroundColor = selected ? Theme.NightLeaf : Theme.Card,
            TextColor = selected ? Theme.OnDark : Theme.Ink
        };
        SemanticProperties.SetDescription(b, selected ? $"{text}, selected" : text);
        b.Clicked += (_, _) => onTap();
        return b;
    }

    /// <summary>A text field. Put it in a <see cref="Box"/>.</summary>
    public static Entry Field(string placeholder, Keyboard keyboard, bool password = false) => new()
    {
        Placeholder = placeholder,
        PlaceholderColor = Theme.Muted,
        Keyboard = keyboard,
        IsPassword = password,
        IsSpellCheckEnabled = false,
        IsTextPredictionEnabled = false,
        FontFamily = Font(Weight.Regular),
        FontSize = 16,
        TextColor = Theme.Ink,
        BackgroundColor = Colors.Transparent
    };

    public static Border Box(View field) => new()
    {
        Content = field,
        Padding = new Thickness(18, 4),
        MinimumHeightRequest = 52,
        BackgroundColor = Theme.Card,
        Stroke = Theme.Outline,
        StrokeThickness = 1.5,
        StrokeShape = new RoundRectangle { CornerRadius = 20 }
    };

    public static Button Primary(string text, Action onTap, bool enabled = true, Color? background = null)
    {
        var b = new Button
        {
            Text = text,
            FontSize = 17,
            FontFamily = Font(Weight.SemiBold),
            CornerRadius = 29,
            HeightRequest = 58,
            BackgroundColor = enabled ? background ?? Theme.Leaf : Theme.Disabled,
            TextColor = enabled ? Theme.OnLeaf : Theme.Ink,
            IsEnabled = enabled
        };
        b.Clicked += (_, _) => onTap();
        return b;
    }

    public static Button Plain(string text, Action onTap, Color? color = null)
    {
        var b = new Button
        {
            Text = text,
            FontSize = 16,
            FontFamily = Font(Weight.SemiBold),
            BackgroundColor = Colors.Transparent,
            TextColor = color ?? Theme.Link,
            Padding = new Thickness(8, 0),
            MinimumHeightRequest = 44
        };
        b.Clicked += (_, _) => onTap();
        return b;
    }

    /// <summary>A round icon button (close, back) with a spoken label.</summary>
    public static Border IconButton(string icon, string label, Action onTap, Color? background = null)
    {
        var b = Tile(icon, background ?? Theme.Chip, Theme.Ink, 48, 24, 16, 2.2);
        SemanticProperties.SetDescription(b, label);
        b.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        return b;
    }

    /// <summary>A bottom action area with a hairline above it.</summary>
    public static View Footer(View content, Color? background = null) => new VerticalStackLayout
    {
        BackgroundColor = background ?? Theme.Page,
        Children =
        {
            new BoxView { HeightRequest = 1, Color = Theme.Border },
            new ContentView { Content = content, Padding = new Thickness(20, 12, 20, 24) }
        }
    };

    public static FlexLayout Wrap(IEnumerable<View> children)
    {
        var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var c in children)
        {
            // A row counts as full before its last margin is added, and shrinking to make room for that would clip the labels.
            FlexLayout.SetShrink(c, 0);
            f.Children.Add(c);
        }
        return f;
    }

    /// <summary>A horizontal meter: <paramref name="value"/> of the track filled.</summary>
    public static Grid Bar(double value, Color fill, Color track, double height = 8)
    {
        value = Math.Clamp(value, 0, 1);
        var g = new Grid { HeightRequest = height, ColumnSpacing = 0 };
        g.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(value, 0.0001), GridUnitType.Star)));
        g.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(1 - value, 0.0001), GridUnitType.Star)));
        var background = new Border { BackgroundColor = track, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 } };
        g.Add(background);
        Grid.SetColumnSpan(background, 2);
        if (value > 0) g.Add(new Border { BackgroundColor = fill, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 } }, 0);
        return g;
    }

    public static Task Alert(string title, string message) =>
        Application.Current?.Windows.FirstOrDefault()?.Page?.DisplayAlertAsync(title, message, "OK") ?? Task.CompletedTask;

    /// <summary>App-wide defaults so any label or button not built here still matches.</summary>
    public static ResourceDictionary Styles()
    {
        var r = new ResourceDictionary();
        r.Add(new Style(typeof(Label)) { Setters = { new Setter { Property = Label.FontFamilyProperty, Value = Font(Weight.Regular) }, new Setter { Property = Label.TextColorProperty, Value = Theme.Ink } } });
        r.Add(new Style(typeof(Button)) { Setters = { new Setter { Property = Button.FontFamilyProperty, Value = Font(Weight.SemiBold) } } });
        r.Add(new Style(typeof(ContentPage)) { ApplyToDerivedTypes = true, Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Theme.Page } } });
        return r;
    }
}
