using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

public enum CheckInStep { Hunger, Eat, Unsure, Pull, Wave, Picture, Choices, Done }

/// <summary>
/// The check-in, one question per screen. Hunger comes first, and "Yes" leads to eating and nowhere else.
/// Then the pull, a few slow breaths and a choice. Hunger and the choice are kept only by someone who has said yes to that.
/// </summary>
public sealed class CheckInPage : ContentPage
{
    private static readonly string[] HungerAnswers = ["Yes", "No", "Not sure"]; // in the order of PhysicalHunger
    private static readonly LoopChoice[] Picks = [LoopChoice.Ate, LoopChoice.Waited, LoopChoice.Skipped];

    private readonly ForecastStore _store;
    private readonly HashSet<Cue> _cues = [];
    private readonly HashSet<string> _unfolded = [];
    private readonly Grid _screen = new() { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
    private CheckInStep _step = CheckInStep.Hunger;
    private Mood? _mood;
    private bool? _ateLately; // only decides whether to suggest eating; never sent or kept
    private int _level; // 0 until someone moves the flower, so nobody saves an answer they didn't give
    private bool _later; // the question about keeping answers couldn't be saved, so it waits for another time
    private bool _busy;
    private bool _afterChoice; // ended on a choice, rather than on "Just note it"
    private bool _closed;
    private bool _error;
    private Sea? _sea;
    private Sheet? _sheet;
    private View? _behind;
    private Action? _turning; // ends the page turn that's under way
    private PaintedFlower? _flower;
    private Action? _refreshDone;

    public CheckInPage(ForecastStore store)
    {
        _store = store;
        Content = _screen;
        Show(CheckInStep.Hunger);
    }

    private bool Asking => _store.Asks is { KeepAnswers: null } && !_later;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _store.Changed += OnChanged;
        SystemBars.UseDarkText(BackgroundColor.GetLuminosity() > .5f);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _store.Changed -= OnChanged;
        if (_sea is not null) _sea.Playing = false;
    }

    protected override bool OnBackButtonPressed()
    {
        if (_step is CheckInStep.Pull or CheckInStep.Unsure) Show(CheckInStep.Hunger);
        else Close();
        return true;
    }

#if DEBUG
    /// <summary>Opens at one step, with a pull already given, for the simulator's pictures.</summary>
    public void ShowExample(CheckInStep step)
    {
        _level = 7;
        _mood = Mood.Stressed;
        Show(step);
    }

    /// <summary>Then moves on to another step, stopped partway.</summary>
    public void ShowNext(CheckInStep step, double held) => Loaded += async (_, _) =>
    {
        await Task.Delay(3000);
        Motion.Held = held;
        Show(step);
        _screen.AbortAnimation("Melt");
    };
#endif

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(() => _refreshDone?.Invoke());

    private async void Close()
    {
        _closed = true;
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
    }

    private void Show(CheckInStep step)
    {
        var back = _step is CheckInStep.Pull or CheckInStep.Unsure && step == CheckInStep.Hunger;
        _step = step;
        _error = false;
        _refreshDone = null;
        if (step is not (CheckInStep.Wave or CheckInStep.Picture or CheckInStep.Choices) && _sea is not null)
        {
            _sea.Playing = false;
            _sea = null;
        }
        BackgroundColor = step switch
        {
            CheckInStep.Eat or CheckInStep.Unsure => Painted ? Theme.Shade : Theme.Leaf,
            CheckInStep.Hunger when Painted && !Asking => Theme.PaintedSky(GardenSight.LightAt(Now)).Top,
            CheckInStep.Wave or CheckInStep.Picture or CheckInStep.Choices or CheckInStep.Done when Painted => PaintedSea.Top,
            CheckInStep.Pull when Painted => Theme.PaintedSky(GardenSight.LightAt(Now)).Top,
            CheckInStep.Wave or CheckInStep.Picture or CheckInStep.Choices => Theme.WaveSky,
            CheckInStep.Done => Theme.Soft,
            _ => Theme.Page
        };
        SystemBars.UseDarkText(BackgroundColor.GetLuminosity() > .5f);
        switch (step)
        {
            case CheckInStep.Hunger when Asking: Ask(); break;
            case CheckInStep.Hunger: Hunger(back); break;
            case CheckInStep.Eat: Eat(Notes.Enjoy, Notes.Whatever); break;
            case CheckInStep.Unsure:
                Eat("Not sure is fine.", "If it's been a while since you ate, eating is a good answer.",
                    UI.Primary("I ate recently, keep going", () => Show(CheckInStep.Pull), background: Theme.Stem));
                break;
            case CheckInStep.Pull: Pull(); break;
            case CheckInStep.Done: Done(); break;
            default: Wave(); break;
        }
    }

    // ---------- Layout shared by the steps ----------

    /// <summary>
    /// What scrolls, and what stays at the bottom. In the garden a vine turns from one screen to the next, and in the ocean look new screens drift in from the
    /// side. A screen with the same view behind it as the one before keeps that view, and only its words change.
    /// </summary>
    private void Place(Label heading, View body, View? end = null, View? behind = null, bool back = false)
    {
        body.MaximumWidthRequest = 600;
        var step = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        step.Add(new ScrollView { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Never }, 0, 0);
        if (end is not null)
        {
            end.MaximumWidthRequest = 600;
            step.Add(end, 0, 1);
        }
        step.SafeAreaEdges = new SafeAreaEdges(Sheets.Side, SafeAreaRegions.Container, Sheets.Side, SafeAreaRegions.Container);
        _turning?.Invoke();
        var turned = false;
        if (behind is not null && ReferenceEquals(behind, _behind) && _sheet is { } same)
        {
            same.Ground.RemoveAt(same.Ground.Count - 1);
            same.Ground.Add(step);
        }
        else
        {
            var (old, next) = (_sheet, behind is null ? new Sheet(step) : new Sheet(behind, step));
            next.Ground.BackgroundColor = BackgroundColor;
            (_sheet, _behind) = (next, behind);
            _screen.Add(next);
            if (old is not null)
            {
                turned = Vines.Grow && _screen.Width > 0 && !_error; // the same question again with a problem isn't a new page
                if (!turned) _screen.Remove(old);
                else if (_flower is { } flower && _sea is not null)
                {
                    _turning = Vines.Melt(_screen, old, next, Turned);
                    flower.LetGo(old.Ground);
                }
                else _turning = Vines.Turn(_screen, old, next, back, Turned);
            }
            void Turned()
            {
                _turning = null;
                _screen.Remove(old);
            }
        }
        if (_step != CheckInStep.Pull) _flower = null;

        if (!Motion.Reduced && !turned)
            step.Loaded += (_, _) => new Animation(v => { step.Opacity = v; step.TranslationX = 28 * (1 - v); }, 0, 1, Easing.CubicOut).Commit(step, "Arrive", 16, 320);
        // The words change in place, so move a screen reader to the new heading, as a new page would.
        heading.Loaded += (_, _) => heading.SetSemanticFocus();
    }

    private static VerticalStackLayout Column(params View[] views) => UI.Stack(14, views).WithPadding(new Thickness(24, 16, 24, 20));

    private static View End(params View[] views) => UI.Stack(12, views).WithPadding(new Thickness(24, 16));

    private static Label Lead(string text, Color? color = null)
    {
        var lead = UI.Body(text, 18);
        lead.TextColor = color ?? Theme.Body;
        lead.MaximumWidthRequest = 420;
        lead.HorizontalOptions = LayoutOptions.Start;
        return lead;
    }

    private static View Left(View view) => view.Also(v => v.HorizontalOptions = LayoutOptions.Start);

    private static Button Light(string text, Action onTap)
    {
        var button = UI.Primary(text, onTap, background: Theme.OnDark);
        button.TextColor = Theme.Ink;
        return button;
    }

    private static View Support() => UI.WebLink("Find support", "support", 14);

    // ---------- Permission, once ----------

    private void Ask()
    {
        var heading = UI.Heading(LoopText.AskTitle, 36);
        var words = Column(Left(UI.IconButton(Icons.Close, "Close", Close)), heading, Lead(LoopText.AskBody));
        if (_store.Asks!.Again) words.Add(UI.Body(LoopText.AskAgain));
        words.Add(UI.Body(LoopText.AskSmall));
        words.Add(Left(UI.WebLink("Privacy policy", "privacy", 15, Theme.Link)));
        words.Add(UI.Text(Notes.Hunger, 16, Weight.SemiBold));
        Place(heading, words, _error
            ? End(Problem("Couldn't save that. You can still check in, and Salus will ask another time."),
                UI.Primary("Check in anyway", () => { _later = true; Show(CheckInStep.Hunger); }))
            : End(UI.Primary("Yes, remember them", () => Decide(true)), UI.Primary("No, don't keep them", () => Decide(false))));
    }

    private async void Decide(bool keep)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await _store.KeepAnswersAsync(keep);
            Show(CheckInStep.Hunger);
        }
        catch (Exception)
        {
            _error = true;
            Ask();
        }
        finally { _busy = false; }
    }

    private static Label Problem(string text)
    {
        SemanticScreenReader.Announce(text);
        return UI.Text(text, 15, Weight.SemiBold, Theme.DangerText);
    }

    // ---------- Hunger first ----------

    /// <summary>The ocean look's screens are drawn; the garden's are painted.</summary>
    private static bool Painted => Theme.Look != SalusLook.Ocean;

    private static double Now => DateTime.Now.TimeOfDay.TotalHours;

    private void Hunger(bool back)
    {
        var heading = UI.Heading("Are you physically hungry?", 36);
        var lead = UI.Body("A growling stomach, low energy, or a while since you ate.");
        var body = Column(Left(UI.IconButton(Icons.Close, "Close", Close)), heading, lead,
            ChoicesView.Leaves(HungerAnswers, i =>
            {
                var answer = (PhysicalHunger)i;
                _store.NoteHunger(answer);
                Show(answer switch { PhysicalHunger.Yes => CheckInStep.Eat, PhysicalHunger.No => CheckInStep.Pull, _ => CheckInStep.Unsure });
            }),
            Support());
        PaintedGarden? garden = null;
        if (Painted)
        {
            garden = new PaintedGarden(GardenSight.At(Now, .5), soft: true) { Zoom = 1.14 };
            heading.TextColor = lead.TextColor = Theme.LightAt(Now).SkyInk;
            var support = (Button)body[^1]; // it sits on the meadow, which is dark at any hour
            (support.TextColor, support.BackgroundColor, support.CornerRadius, support.Padding) = (Theme.OnDark, Theme.Shade.WithAlpha(.5f), 22, new Thickness(18, 0));
        }
        Place(heading, body, behind: garden, back: back);
    }

    private void Eat(string title, string words, View? other = null)
    {
        var heading = UI.Heading(title, 36);
        heading.TextColor = Theme.OnLeaf;
        if (Painted)
        {
            Place(heading, Column(heading.Also(h => { h.Margin = new Thickness(0, 8, 0, 0); h.HorizontalOptions = LayoutOptions.Start; h.MaximumWidthRequest = 335; }), Lead(words, Theme.OnLeaf)), Buttons(), Table());
            return;
        }
        var sprout = UI.Icon(Icons.Sprout, Theme.OnDark, 76, 4);
        sprout.HorizontalOptions = LayoutOptions.Start;
        sprout.Margin = new Thickness(0, 64, 0, 8);
        Place(heading, Column(sprout, heading, Lead(words, Theme.OnLeaf)), Buttons());

        View Buttons() => other is null ? End(Light("I'll go eat", Close)) : End(Light("I'll go eat", Close), other);
    }

    /// <summary>A laid table, shaded where the words and the buttons are.</summary>
    private static View Table()
    {
        var picture = new Image { Source = "table.webp", Aspect = Aspect.AspectFill };
        if (!Motion.Reduced)
            picture.Loaded += (_, _) => new Animation(v => picture.Scale = v, 1.07, 1, Easing.CubicOut).Commit(picture, "Settle", 16, 2400);
        var shade = new BoxView
        {
            Color = Colors.Transparent,
            Background = new LinearGradientBrush([new GradientStop(Theme.Shade.WithAlpha(.72f), 0), new GradientStop(Theme.Shade.WithAlpha(0), .48f), new GradientStop(Theme.Shade.WithAlpha(0), .7f), new GradientStop(Theme.Shade.WithAlpha(.78f), 1)],
                new Point(0, 0), new Point(0, 1))
        };
        var table = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None), IsClippedToBounds = true, InputTransparent = true, Children = { picture, shade } };
        AutomationProperties.SetExcludedWithChildren(table, true);
        return table;
    }

    // ---------- The pull ----------

    private void Pull()
    {
        var heading = UI.Heading("What's the pull like?", 36);
        var drawn = Painted ? null : new FlowerView(_level) { HeightRequest = 260 };
        _flower = Painted ? new PaintedFlower(_level) { HeightRequest = 300, Margin = new Thickness(-24, 0) } : null;
        var word = UI.Heading("", 30);
        SemanticProperties.SetHeadingLevel(word, SemanticHeadingLevel.None);
        word.HorizontalTextAlignment = TextAlignment.Center;
        AutomationProperties.SetIsInAccessibleTree(word, false); // the slider says it
        var slider = new Slider { Maximum = 10, Value = _level, MinimumTrackColor = Theme.Stem, MaximumTrackColor = Theme.Chip, ThumbColor = Theme.Stem, Margin = new Thickness(6, 0) };

        var note = UI.Primary("Just note it", () => Save(CheckInStep.Done));
        var ride = UI.Primary("Ride the wave", Ride);
        void Update()
        {
            var name = _level == 0 ? "Slide to open it" : CheckInScale.Word(_level);
            word.Text = CheckInScale.ShowNumbers && _level > 0 ? $"{name} ({_level})" : name;
            SemanticProperties.SetDescription(slider, $"Strength of the craving. {name}");
            note.IsEnabled = _level > 0 && !_busy;
            ride.IsEnabled = !_busy;
            note.BackgroundColor = _level > 0 ? Theme.Chip : Theme.Disabled;
            note.TextColor = Theme.Ink;
        }
        slider.ValueChanged += (_, e) =>
        {
            var level = (int)Math.Round(e.NewValue);
            if (level == _level) return;
            _level = level;
            drawn?.Open(level);
            _flower?.Open(level);
            Update();
        };
        slider.DragCompleted += (_, _) => slider.Value = _level;

        var problem = UI.Text("Couldn't save that. Check your connection and try again, or ride the wave anyway.", 15, Weight.SemiBold, Theme.DangerText);
        problem.IsVisible = false;
        _afterSaving = () =>
        {
            Update();
            problem.IsVisible = _error;
            if (_error) SemanticScreenReader.Announce(problem.Text);
        };

        var questions = new ContentView();
        void Ask() => questions.Content = Questions(Ask);
        Ask();

        var lead = UI.Body("Slide, and let it open until it feels right.");
        var body = Column(Left(UI.IconButton(Icons.Back, "Back", () => Show(CheckInStep.Hunger))), heading, lead);
        if (_store.Asks?.Glp is { QuietHunger: true } glp) body.Add(HungerHint(glp.Stage == GlpStage.Stopped ? GlpText.ReturningHint : GlpText.QuietHint));
        body.Add(UI.Stack(8, drawn ?? (View)_flower!, word, slider));
        var more = Painted ? UI.Stack(14) : body;
        more.Add(questions);
        more.Add(UI.Text(Notes.Hunger, 15, Weight.SemiBold));
        more.Add(Support());

        var pair = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        pair.Add(note, 0);
        pair.Add(ride, 1);
        Update();
        var end = End(problem, pair);
        if (_flower is not { } flower)
        {
            Place(heading, body, end);
            return;
        }

        // In the garden the flower stands in soft hills that darken toward its foot, and the questions come up over them on a sheet of paper.
        heading.TextColor = lead.TextColor = Theme.LightAt(Now).SkyInk;
        word.TextColor = Theme.OnDark;
        (slider.MinimumTrackColor, slider.MaximumTrackColor, slider.ThumbColor) = (Theme.BloomHeart, Theme.OnDark.WithAlpha(.38f), Theme.Watch);
        var paper = new Border { Content = more, Padding = new Thickness(24, 26, 24, 20), BackgroundColor = Theme.Page, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28, 28, 0, 0) } };
        var whole = UI.Stack(0, body, paper);
        // The flower is as tall as leaves only the top of the paper showing, so it's clear there's more.
        void Fit()
        {
            if (_screen.Height <= 0 || body.Height <= 0 || end.Height <= 0) return;
            var tall = Math.Clamp(((View)whole.Parent).Height - (body.Height - flower.Height) - 58, 230, 420);
            if (Math.Abs(tall - flower.HeightRequest) > 1) flower.HeightRequest = tall;
        }
        body.SizeChanged += (_, _) => Fit();
        end.SizeChanged += (_, _) => Fit();
        end.BackgroundColor = Theme.Page;
        var hills = new PaintedGarden(new GardenSight(GardenSight.LightAt(Now), .5, Sun: 0), soft: true) { Zoom = 1.34 };
        var dusk = new BoxView
        {
            Color = Colors.Transparent,
            Background = new LinearGradientBrush([new GradientStop(Theme.Shade.WithAlpha(0), .4f), new GradientStop(Theme.Shade.WithAlpha(.78f), .78f)], new Point(0, 0), new Point(0, 1))
        };
        var foot = new BoxView { Color = Theme.Page, HeightRequest = 70, VerticalOptions = LayoutOptions.End }; // the paper carries on under the phone's bottom edge
        var land = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None), InputTransparent = true, Children = { hills, dusk, foot } };
        AutomationProperties.SetExcludedWithChildren(land, true);
        Place(heading, whole, end, land);
    }

    private Action? _afterSaving;

    /// <summary>The optional questions under the flower, drawn again after each answer while the flower stays put.</summary>
    private View Questions(Action again)
    {
        // Without permission, only the tags Salus has always had.
        IEnumerable<Mood> moods = _store.KeepsAnswers ? Enum.GetValues<Mood>() : [Mood.Stressed, Mood.Bored];
        var feeling = new Label
        {
            FormattedText = new FormattedString
            {
                Spans =
                {
                    new Span { Text = "How are you feeling? ", FontFamily = UI.Font(Weight.SemiBold), FontSize = 16, TextColor = Theme.Ink },
                    new Span { Text = "Optional", FontFamily = UI.Font(Weight.Regular), FontSize = 16, TextColor = Theme.Muted }
                }
            }
        };
        var all = UI.Stack(16, UI.Stack(10, feeling, UI.Wrap(moods.Select(mood => (View)UI.Pill(CueText.Of(mood), _mood == mood, () =>
        {
            _mood = _mood == mood ? null : mood;
            _ateLately = null;
            again();
        })))));
        if (Cues.Unclear(_mood))
        {
            all.Add(UI.Stack(10, UI.Text(CueText.LastAte, 16, Weight.SemiBold), UI.Wrap(
            [
                UI.Pill("In the last couple of hours", _ateLately == true, () => { _ateLately = true; again(); }),
                UI.Pill("Longer ago, or not sure", _ateLately == false, () => { _ateLately = false; again(); })
            ])));
            if (_ateLately == false && !Cues.SoundsLikeHunger(_cues)) all.Add(HungerHint(CueText.SoundsLikeHunger));
        }
        all.Add(UI.Stack(0, Line(), CueGroup("Anything around you?", Cues.Outside, again), Line(),
            CueGroup("Anything in your body?", [.. Cues.Body.Where(c => _store.KeepsAnswers || !Cues.NeedsPermission(c))], again), Line()));
        if (Cues.SoundsLikeHunger(_cues)) all.Add(HungerHint(CueText.SoundsLikeHunger));
        return all;
    }

    private static BoxView Line() => new() { HeightRequest = 1, Color = Theme.Border };

    /// <summary>Folded away until wanted, so the screen stays quiet. What's picked still shows when it's closed.</summary>
    private View CueGroup(string title, IReadOnlyList<Cue> cues, Action again)
    {
        var open = _unfolded.Contains(title);
        var picked = string.Join(", ", cues.Where(_cues.Contains).Select(CueText.Of));
        var words = UI.Stack(2, UI.Text(title, 16, Weight.SemiBold));
        if (picked.Length > 0) words.Add(UI.Text(picked, 15, Weight.Regular, Theme.Muted));
        words.VerticalOptions = LayoutOptions.Center;
        var arrow = UI.Icon(Icons.Back, Theme.Muted, 13, 2.2);
        arrow.Rotation = open ? 90 : -90;
        var row = new Grid
        {
            MinimumHeightRequest = 56, Padding = new Thickness(0, 10), BackgroundColor = Colors.Transparent, // so all of it can be tapped
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        row.Add(words, 0);
        row.Add(arrow, 1);
        SemanticProperties.SetDescription(row, $"{title} {(picked.Length > 0 ? picked + ". " : "")}{(open ? "Open" : "Closed")}");
        row.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(() =>
            {
                if (!_unfolded.Remove(title)) _unfolded.Add(title);
                again();
            })
        });
        if (!open) return row;
        return UI.Stack(4, row, UI.Wrap(cues.Select(cue => (View)UI.Pill(CueText.Of(cue), _cues.Contains(cue), () =>
        {
            if (!_cues.Remove(cue)) _cues.Add(cue);
            again();
        }))).Also(w => w.Margin = new Thickness(0, 0, 0, 8)));
    }

    private View HungerHint(string words) => UI.Card(
        UI.Stack(12, UI.Text(words, 16, Weight.SemiBold), Left(UI.Pill("I'll go eat", false, () => Show(CheckInStep.Eat)).Also(b => { b.Margin = 0; b.BorderWidth = 0; }))),
        Theme.Sage, outline: false, radius: 22, padding: 18);

    /// <summary>The wave is there for anyone who wants it: with nothing to save, or after saving has failed once.</summary>
    private void Ride()
    {
        if (_level > 0 && !_error) Save(CheckInStep.Wave);
        else if (!_busy) Show(CheckInStep.Wave);
    }

    private async void Save(CheckInStep next)
    {
        if (_busy || _level == 0) return;
        _busy = true;
        _error = false;
        _afterSaving?.Invoke();
        try { await _store.CheckInAsync(_level, _cues, _mood); }
        catch (Exception) { _error = true; }
        _busy = false;
        if (_closed || _step != CheckInStep.Pull) return; // they went back or closed it meanwhile
        if (_error) _afterSaving?.Invoke();
        else Show(next);
    }

    // ---------- The wave ----------

    /// <summary>A few slow breaths, then picturing it, then a choice. Every choice ends the same way.</summary>
    private void Wave()
    {
        _sea ??= Painted ? new PaintedSea(playing: !Motion.Reduced, from: _flower?.HeartOn(_screen)) : new SeaView(playing: !Motion.Reduced);
        var ink = Painted ? PaintedSea.Ink : Theme.Ink;
        var sea = _sea;
        var top = new Grid { Children = { Chip("Leave", Close).Also(b => b.HorizontalOptions = LayoutOptions.Start) } };
        var heading = UI.Heading("", 36);
        heading.TextColor = ink;
        if (!Motion.Reduced)
        {
            var pause = Chip(sea.Playing || !sea.IsLoaded ? "Pause" : "Resume", () => { });
            pause.HorizontalOptions = LayoutOptions.End;
            pause.Clicked += (_, _) =>
            {
                sea.Playing = !sea.Playing;
                pause.Text = sea.Playing ? "Pause" : "Resume";
                if (!sea.Playing && _step == CheckInStep.Wave) { heading.Text = "Breathe slowly"; heading.Opacity = 1; }
            };
            top.Add(pause);
        }

        sea.Moved = null;
        var ready = End(Light("When you're ready", () => Show(_step == CheckInStep.Wave ? CheckInStep.Picture : CheckInStep.Choices)));
        switch (_step)
        {
            case CheckInStep.Wave:
                heading.Text = "Breathe slowly";
                SemanticProperties.SetDescription(heading, "Breathe slowly, in and out");
                sea.Moved = seconds =>
                {
                    if (!sea.Playing) return;
                    heading.Text = Swell.BreathingIn(seconds) ? "Breathe in" : "Breathe out";
                    var share = seconds % Swell.Breath / Swell.Breath;
                    heading.Opacity = Math.Min(1, Math.Min(share, 1 - share) * 10);
                };
                Place(heading, Column(top, heading, Lead("Notice the craving. There's nothing to fix.", ink)), ready, sea);
                break;
            case CheckInStep.Picture:
                heading.Text = "Picture eating it";
                Place(heading, Column(top, heading, Lead("The first bite. The last one. How do you feel a little later?", ink)), ready, sea);
                break;
            default:
                heading.Text = "What would you like?";
                Place(heading, Column(top, heading, Lead("Every answer is a complete one. If you're hungry, eat.", ink),
                    ChoicesView.Clouds([.. Picks.Select(c => LoopText.Choices[c])], i =>
                    {
                        _afterChoice = true;
                        _store.NoteChoice(Picks[i], _level > 0 ? _level : null);
                        Show(CheckInStep.Done);
                    }).Also(c => c.Margin = new Thickness(-10, 20, -10, 0))), behind: sea);
                break;
        }
    }

    private static Button Chip(string text, Action onTap)
    {
        var chip = UI.Pill(text, false, onTap);
        chip.Margin = 0;
        chip.BorderWidth = 0;
        return chip;
    }

    // ---------- The end ----------

    /// <summary>The same ending whatever someone chose: eating is as complete an answer as any other.</summary>
    private void Done()
    {
        var heading = UI.Heading("Noticed.", 36);
        var seedling = new GraphicsView { Drawable = new SeedlingDrawing(), BackgroundColor = Colors.Transparent, HeightRequest = 230, Margin = new Thickness(0, 56, 0, 12) };
        AutomationProperties.SetIsInAccessibleTree(seedling, false);
        var later = UI.Body("Open Salus again in a little while and it will ask one small question about how it felt.");
        _refreshDone = () => later.IsVisible = _store.ChoiceKept;
        _refreshDone();
        var lead = Lead("That's all there is to do. Salus learns a little from each check-in.");
        var words = Painted ? Column(heading, lead) : Column(seedling, heading, lead);
        var before = UI.Body(_store.HelpedBefore ?? "");
        if (before.Text.Length > 0 && _afterChoice) words.Add(before);
        words.Add(later);
        if (!Painted)
        {
            Place(heading, words, End(UI.Primary("Back to my day", Close)));
            return;
        }
        heading.FontSize = 52;
        heading.Margin = new Thickness(0, 44, 0, 0);
        heading.TextColor = lead.TextColor = before.TextColor = later.TextColor = PaintedSea.Ink;
        Place(heading, words, End(Light("Back to my day", Close)), new PaintedSea(playing: false, shore: .74));
    }
}
