using System.Runtime.Versioning;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Health.Connect;
using Android.Health.Connect.DataTypes;
using Android.OS;
using CravingForecast.Core;
using CravingForecast.Mobile.Services;
using Java.Time;

namespace CravingForecast.Mobile.Health;

/// <summary>
/// Reads last night's sleep and yesterday's steps from Health Connect (read-only), which is part of Android from version 14.
/// Older phones need a separate app for it, so there Salus keeps asking "How did you sleep?" each morning instead.
/// </summary>
public sealed class HealthConnectSignals : IHealthSignals
{
    private static Context Phone => Android.App.Application.Context;

    [SupportedOSPlatformGuard("android34.0")]
    public bool IsAvailable => OperatingSystem.IsAndroidVersionAtLeast(34) && Phone.GetSystemService(Context.HealthconnectService) is HealthConnectManager;

    private static bool May(string permission) => Phone.CheckSelfPermission(permission) == Permission.Granted;

    public async Task<bool> AskAsync()
    {
        if (!IsAvailable) return false;
        if (!May(Reading.Sleep) || !May(Reading.Steps)) await Permissions.RequestAsync<Reading>();
        return May(Reading.Sleep) || May(Reading.Steps); // either one is a yes
    }

    public void OpenSettings()
    {
        if (!IsAvailable) return;
        var open = new Intent(HealthConnectManager.ActionManageHealthPermissions).PutExtra(Intent.ExtraPackageName, Phone.PackageName).AddFlags(ActivityFlags.NewTask);
        try { Phone.StartActivity(open); }
        catch (ActivityNotFoundException) { Microsoft.Maui.ApplicationModel.AppInfo.ShowSettingsUI(); }
    }

    public async Task<SleepQuality?> GetLastNightSleepAsync() => IsAvailable && May(Reading.Sleep) ? await SleepAsync() : null;
    public async Task<ActivityLevel?> GetYesterdayActivityAsync() => IsAvailable && May(Reading.Steps) ? await ActivityAsync() : null;

    [SupportedOSPlatform("android34.0")]
    private static async Task<SleepQuality?> SleepAsync()
    {
        var nights = (await ReadAsync<SleepSessionRecord>(DateTime.Today.AddHours(-6), DateTime.Now)).ToList(); // from 6 PM yesterday
        var asleep = nights.SelectMany(night => SignalClassifier.Asleep(At(night.StartTime), At(night.EndTime), night.Stages
            .Where(stage => stage.Type is SleepStageType.Awake or SleepStageType.AwakeInBed or SleepStageType.AwakeOutOfBed)
            .Select(stage => (At(stage.StartTime), At(stage.EndTime))))).ToList();
        return asleep.Count == 0 ? null : SignalClassifier.Sleep(SignalClassifier.HoursAsleep(asleep));
    }

    [SupportedOSPlatform("android34.0")]
    private static async Task<ActivityLevel?> ActivityAsync()
    {
        // Health Connect adds these up itself, so steps that a phone and a watch both counted aren't counted twice.
        var request = new AggregateRecordsRequest.Builder(Between(DateTime.Today.AddDays(-1), DateTime.Today)).AddAggregationType(StepsRecord.StepsCountTotal).Build();
        var total = await CallAsync<AggregateRecordsResponse>((store, answer) => store.Aggregate(request, Phone.MainExecutor!, answer));
        return total.Get(StepsRecord.StepsCountTotal) is Java.Lang.Number steps ? SignalClassifier.Activity(steps.LongValue()) : null;
    }

    [SupportedOSPlatform("android34.0")]
    private static async Task<IEnumerable<T>> ReadAsync<T>(DateTime from, DateTime to) where T : Record
    {
        var request = new ReadRecordsRequestUsingFilters.Builder(Java.Lang.Class.FromType(typeof(T))).SetTimeRangeFilter(Between(from, to)).Build();
        return (await CallAsync<ReadRecordsResponse>((store, answer) => store.ReadRecords(request, Phone.MainExecutor!, answer))).Records.OfType<T>();
    }

    /// <summary>Waits for Health Connect's answer, but not for long: the forecast matters more.</summary>
    [SupportedOSPlatform("android34.0")]
    internal static async Task<T> CallAsync<T>(Action<HealthConnectManager, IOutcomeReceiver> call) where T : Java.Lang.Object
    {
        var answer = new Answer();
        call((HealthConnectManager)Phone.GetSystemService(Context.HealthconnectService)!, answer);
        return (T)await answer.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [SupportedOSPlatform("android34.0")]
    private static ITimeRangeFilter Between(DateTime from, DateTime to) => new TimeInstantRangeFilter.Builder().SetStartTime(Instant(from)).SetEndTime(Instant(to)).Build();

    internal static Instant Instant(DateTime local) => Java.Time.Instant.OfEpochMilli(new DateTimeOffset(local).ToUnixTimeMilliseconds())!;
    private static DateTimeOffset At(Instant at) => DateTimeOffset.FromUnixTimeMilliseconds(at.ToEpochMilli());

    [SupportedOSPlatform("android34.0")]
    private sealed class Answer : Java.Lang.Object, IOutcomeReceiver
    {
        private readonly TaskCompletionSource<Java.Lang.Object> _source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<Java.Lang.Object> Task => _source.Task;
        public void OnResult(Java.Lang.Object? result) => _source.TrySetResult(result!);
        public void OnError(Java.Lang.Object? error) => _source.TrySetException(new InvalidOperationException($"Health Connect said no: {error}"));
    }

    private sealed class Reading : Permissions.BasePlatformPermission
    {
        public const string Sleep = "android.permission.health.READ_SLEEP", Steps = "android.permission.health.READ_STEPS";
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions => [(Sleep, true), (Steps, true)];
    }
}

/// <summary>Health Connect's own screens link here to say what Salus does with the data. It opens the privacy policy, and Android won't offer Health Connect without it.</summary>
[Activity(Exported = true, Theme = "@android:style/Theme.NoDisplay", Permission = "android.permission.START_VIEW_PERMISSION_USAGE")]
[IntentFilter(["android.intent.action.VIEW_PERMISSION_USAGE"], Categories = ["android.intent.category.HEALTH_PERMISSIONS"])]
public sealed class HealthPrivacyActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        try { StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(ApiConfig.Hosted + "privacy"))); }
        catch (ActivityNotFoundException) { /* no browser on this phone */ }
        Finish();
    }
}
