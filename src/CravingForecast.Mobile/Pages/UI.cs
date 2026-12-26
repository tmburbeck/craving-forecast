using System.Globalization;
using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using Microsoft.Maui.Controls.Shapes;
using ShapePath = Microsoft.Maui.Controls.Shapes.Path;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The Salus colors, garden first and ocean second, with the same names and values as the web app's wwwroot/css/theme.css and ocean.css.
/// Change them together. Screens and artwork only use these names. Used only where screens are built and drawn, which is one thread.
/// </summary>
public static class Theme
{
    // Paper
    public static Color Page => Of("#EFE9DB", "#E9ECE7");
    public static Color Card => Of("#FBF8F0", "#FAFAF5");
    public static Color Sage => Of("#C9C99B", "#BDD0CC");
    public static Color Chip => Of("#DCD8BF", "#D0DCD9");
    public static Color Soft => Of("#E2E0C8", "#DCE5E2");
    public static Color Border => Of("#D6CFB9", "#C6D2CF");
    public static Color Outline => Of("#858167", "#6A7F83");

    // Words
    public static Color Ink => Of("#26291F", "#18272F");
    public static Color Body => Of("#4B4C38", "#3A4C54");
    public static Color Muted => Of("#5C5B45", "#4C5F66");
    public static Color Link => Of("#3F4F2E", "#1B4C5E");
    public static Color OnDark => Of("#EFE9DB", "#EDF1EC");
    public static Color OnDarkMuted => Of("#D3D3BC", "#C3D3D5");

    // Things to press
    public static Color Leaf => Of("#4A5D34", "#1F5468");
    public static Color OnLeaf => Of("#FFFFFF", "#FFFFFF");
    public static Color NightLeaf => Of("#2F3B29", "#14303D");
    public static Color NightLeafRaised => Of("#3E4C36", "#1F4656");
    public static Color Disabled => Of("#A19F86", "#9AAAAC");

    // Calm, some pull, craving window
    public static Color Calm => Of("#A9B47A", "#8DB8B0");
    public static Color Watch => Of("#C8A05A", "#CFAB6B");
    public static Color Danger => Of("#7E4356", "#3F4274");
    public static Color WatchText => Of("#6F5216", "#684E18");
    public static Color DangerText => Of("#7E4356", "#3F4274");

    // The craving flower, from bud to full bloom: its middle, its color and its tip
    public static (Color Deep, Color Main, Color Tip) Bud => (Of("#7D8A4C", "#5E9186"), Of("#A3AE6C", "#8DBAAE"), Of("#C3C98F", "#BCD8CD"));
    public static (Color Deep, Color Main, Color Tip) Half => (Of("#B98F45", "#B2955A"), Of("#CFAA68", "#D3BA86"), Of("#E2C58C", "#E8D8B0"));
    public static (Color Deep, Color Main, Color Tip) Late => (Of("#644422", "#3C5C73"), Of("#8E6839", "#5D7F96"), Of("#BB965C", "#96B1C2"));
    public static (Color Deep, Color Main, Color Tip) Full => (Of("#542A3B", "#272950"), Of("#7E4356", "#3F4274"), Of("#A3687B", "#7A7DAF"));
    public static Color FlowerHeart => Of("#8A6A2C", "#8A6A2C");
    public static Color Pollen => Of("#E8C777", "#EAD08A");

    // The breathing wave
    public static Color WaveSky => Of("#E0E1D3", "#D6E3E4");
    public static Color WaveGlow => Of("#EBD3A0", "#F0DEB4");
    public static Color Wave1 => Of("#B7C0AA", "#A3C5C6");
    public static Color Wave2 => Of("#7B8C74", "#558D97");
    public static Color Wave3 => Of("#2F4038", "#1C4C5E");
    public static Color WaveDeep => Of("#101A16", "#0A1F2B");
    public static Color WaveLine => Of("#FBF8F0", "#FAFAF5");

    // The sleep dot. A word always sits beside it, and none of these is red.
    public static Color Sleep(SleepQuality sleep) => sleep switch
    {
        SleepQuality.Good => Of("#7F9A4A", "#4F9A8E"),
        SleepQuality.Ok => Of("#D6A743", "#D6A743"),
        _ => Of("#A5652C", "#A5652C")
    };

    // Plants and soil
    public static Color Stem => Of("#3F4F2E", "#2C5A58");
    public static Color Leaf1 => Of("#56693A", "#3C7873");
    public static Color Leaf2 => Of("#8C9A58", "#84AC9C");
    public static Color Leaf3 => Of("#6E8048", "#5A918B");
    public static Color BloomHeart => Of("#E2BE6A", "#E6CF95");
    public static Color Sunlit => Of("#F4EBC8", "#F4ECD2");
    public static Color Shade => Of("#1E2413", "#0D2230");

    // Vesta: her plinth, and the flame while she writes
    public static Color Stone => Of("#C4B796", "#C9C1AB");
    public static Color StoneLight => Of("#D9CFB2", "#DDD7C5");
    public static Color StoneShade => Of("#A3966F", "#A29A85");
    public static Color Flame => Of("#D08F3C", "#D08F3C");
    public static Color FlameHeart => Of("#F1DDA6", "#F1DDA6");

    // The painted garden (PaintedGarden.cs, Vines.cs), which only the garden look shows: the web app's --painted names
    public static Color SunDisc { get; } = Color.FromArgb("#FFFBEB");
    public static Color Moon { get; } = Color.FromArgb("#F2EBCC");
    public static Color RailHigh { get; } = Color.FromArgb("#F0CE7C");
    public static Color BeadLight { get; } = Color.FromArgb("#FFF6D8");
    public static Color BeadEdge { get; } = Color.FromArgb("#C98F36");
    public static Color VineEdge { get; } = Color.FromArgb("#1E2914");
    public static Color VineBody { get; } = Color.FromArgb("#566B36");
    public static Color VineLight { get; } = Color.FromArgb("#B4BE86");
    public static Color VineShadow { get; } = Color.FromArgb("#0E0A06");

    // Five lights, from dawn to night: the top of the sky, its foot, and the sun. The hills' own light is in their pictures.
    private static readonly (Color Top, Color Low, Color Sun)[] Painted =
    [
        (Color.FromArgb("#CCD4C4"), Color.FromArgb("#F5E0B3"), Color.FromArgb("#FFDB8F")),
        (Color.FromArgb("#B8C9C4"), Color.FromArgb("#F0EDD9"), Color.FromArgb("#FFF2C2")),
        (Color.FromArgb("#C9CFB8"), Color.FromArgb("#F7D994"), Color.FromArgb("#FFCC66")),
        (Color.FromArgb("#2B3B40"), Color.FromArgb("#CC8F40"), Color.FromArgb("#FAA83D")),
        (Color.FromArgb("#0B1216"), Color.FromArgb("#1F2E33"), Color.FromArgb("#997F4D"))
    ];

    /// <summary>The painted sky at a light from 0 to 4 (see <see cref="GardenSight"/>).</summary>
    public static (Color Top, Color Low, Color Sun) PaintedSky(double light)
    {
        var i = Math.Clamp((int)light, 0, Painted.Length - 2);
        var (a, b, t) = (Painted[i], Painted[i + 1], (float)(light - i));
        return (Mix(a.Top, b.Top, t), Mix(a.Low, b.Low, t), Mix(a.Sun, b.Sun, t));
    }

    public static Color Mix(Color a, Color b, float much) => new(a.Red + (b.Red - a.Red) * much, a.Green + (b.Green - a.Green) * much, a.Blue + (b.Blue - a.Blue) * much);

    // The light changes with the hour being looked at: dawn, day, dusk and night.
    private static readonly Light[] Garden =
    [
        new("#EBDCC6", "#26291F", "#CFC3A8", "#8F9E6C", "#B8923F", "#5A4231", "#D08F3C", "#66783F", "#9BA65C", "#F4EBC8", "#8A4B5C"),
        new("#DDE2D6", "#26291F", "#B9C2A8", "#7F9160", "#C8A05A", "#4F3828", "#DDA63A", "#4E612F", "#A3AC62", "#F4EBC8", "#8A4B5C"),
        new("#DDBB90", "#26291F", "#B8977A", "#5F7048", "#7A4653", "#423025", "#B0602C", "#3E5028", "#86934F", "#F4EBC8", "#8A4B5C"),
        new("#1F2729", "#EFE9DB", "#2C3A3A", "#34452F", "#75697E", "#2A231E", "#EFE3BF", "#4E6140", "#6B7C4C", "#A8A7B0", "#CDBFCB")
    ];
    private static readonly Light[] Ocean =
    [
        new("#E8DFCC", "#18272F", "#A9C0BF", "#2B6675", "#7DB0AC", "#DCC7A0", "#DB9A3E", "#4C6A55", "#93995F", "#F1F5EC", "#46598C")
        {
            Rock = Color.FromArgb("#7F9599"), OnSoil = Color.FromArgb("#18272F"), Edge = Color.FromArgb("#FBFAF3"), Foam = Color.FromArgb("#FBFAF3"),
            Root = Color.FromArgb("#8C7448"), SoilLine = Color.FromArgb("#A58D5F"), SoilShade = Color.FromArgb("#6B5530")
        },
        new("#D5E3E5", "#18272F", "#9FC0C6", "#1E6074", "#6FAFB0", "#E0CDA8", "#E2AE49", "#45684F", "#98A064", "#F4F8F2", "#46598C")
        {
            Rock = Color.FromArgb("#718E95"), OnSoil = Color.FromArgb("#18272F"), Edge = Color.FromArgb("#FBFAF3"), Foam = Color.FromArgb("#FBFAF3"),
            Root = Color.FromArgb("#8C7448"), SoilLine = Color.FromArgb("#A58D5F"), SoilShade = Color.FromArgb("#6B5530")
        },
        new("#D3BE9F", "#18272F", "#8E9AA6", "#28475F", "#6B84A0", "#C4AB82", "#C27430", "#3B5448", "#7C8150", "#EFE9DA", "#46598C")
        {
            Rock = Color.FromArgb("#5C6C7C"), OnSoil = Color.FromArgb("#18272F"), Edge = Color.FromArgb("#FBFAF3"), Foam = Color.FromArgb("#FBFAF3"),
            Root = Color.FromArgb("#8C7448"), SoilLine = Color.FromArgb("#A58D5F"), SoilShade = Color.FromArgb("#6B5530")
        },
        new("#14222E", "#EDF1EC", "#1F3848", "#15394B", "#41708A", "#38424C", "#F0E9D0", "#4F7468", "#7B8B70", "#B4C8D2", "#8C9BCB")
        {
            Rock = Color.FromArgb("#0E1A24"), OnSoil = Color.FromArgb("#EDF1EC"), Edge = Color.FromArgb("#D5E0E2"), Foam = Color.FromArgb("#D5E0E2"),
            Root = Color.FromArgb("#9FABB0"), SoilLine = Color.FromArgb("#8D9AA3"), SoilShade = Color.FromArgb("#0D161E")
        }
    ];

    public static Light LightAt(double hour) => (Look == SalusLook.Ocean ? Ocean : Garden)[(int)DayLandscape.LightAt(hour)];

    /// <summary>The look being drawn. <see cref="App"/> changes it and then draws its screens again, since what's already drawn keeps its colors.</summary>
    public static SalusLook Look { get; private set; }

    public static void Wear(SalusLook look) => Look = look;

    /// <summary>Draws something in a look that may not be the one being worn, for the pictures someone picks between.</summary>
    public static void Draw(SalusLook look, Action draw)
    {
        var worn = Look;
        Look = look;
        try { draw(); }
        finally { Look = worn; }
    }

    private static readonly Dictionary<string, Color> Known = [];

    private static Color Of(string garden, string ocean)
    {
        var name = Look == SalusLook.Ocean ? ocean : garden;
        if (!Known.TryGetValue(name, out var color)) Known[name] = color = Color.FromArgb(name);
        return color;
    }
}

/// <summary>The colors of the land at one time of day.</summary>
public sealed record Light(Color Sky, Color SkyInk, Color FarHill, Color HillLow, Color HillHigh, Color Soil, Color Sun, Color Plant1, Color Plant2, Color Contour, Color Bloom)
{
    public Light(string sky, string skyInk, string farHill, string hillLow, string hillHigh, string soil, string sun, string plant1, string plant2, string contour, string bloom)
        : this(Color.FromArgb(sky), Color.FromArgb(skyInk), Color.FromArgb(farHill), Color.FromArgb(hillLow), Color.FromArgb(hillHigh),
            Color.FromArgb(soil), Color.FromArgb(sun), Color.FromArgb(plant1), Color.FromArgb(plant2), Color.FromArgb(contour), Color.FromArgb(bloom)) { }

    // The garden's soil is dark at any hour. The ocean's sand is pale by day, so its words are dark then.
    public Color OnSoil { get; init; } = Color.FromArgb("#EFE9DB");
    public Color Root { get; init; } = Color.FromArgb("#B89A78");
    public Color SoilLine { get; init; } = Color.FromArgb("#D8C3A0");
    public Color SoilShade { get; init; } = Color.FromArgb("#1D130C");

    /// <summary>Where the ground meets the picture: grass in the garden, foam by the sea.</summary>
    public Color Edge { get; init; } = Plant1;

    // Only the ocean has these.
    public Color Foam { get; init; } = Color.FromArgb("#FBF8F0");
    public Color Rock { get; init; } = FarHill;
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
