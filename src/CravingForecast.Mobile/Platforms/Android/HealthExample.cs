#if DEBUG
using System.Runtime.Versioning;
using Android.App;
using Android.Health.Connect;
using Android.Health.Connect.DataTypes;
using CravingForecast.Core;

// Only debug builds can write, so that android-launch-check.sh has a night to read.
[assembly: UsesPermission("android.permission.health.WRITE_SLEEP")]
[assembly: UsesPermission("android.permission.health.WRITE_STEPS")]

namespace CravingForecast.Mobile.Health;

/// <summary>For the emulator: asks for Health Connect as someone's tap would, saves an example night and a day's walk, and shows what Salus makes of them.</summary>
public sealed class HealthExample : ContentPage
{
    public HealthExample()
    {
        var said = new Label { Text = "Asking", HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        Content = said;
        Loaded += async (_, _) =>
        {
            try
            {
                var health = new HealthConnectSignals();
                await Task.Delay(1500);
                var allowed = await health.AskAsync();
                var before = await health.GetLastNightSleepAsync();
                await Permissions.RequestAsync<Writing>(); // Health Connect adds up steps only from apps that were let in on its own screen
                if (health.IsAvailable) await SaveAsync();
                // Seven and a half hours in bed with 45 minutes awake is a bit short, and 12,000 steps is an active day.
                said.Text = $"Allowed {allowed}. Before: {before?.ToString() ?? "nothing"}. Sleep {await health.GetLastNightSleepAsync()}, steps {await health.GetYesterdayActivityAsync()}.";
            }
            catch (Exception e) { said.Text = $"Failed: {e}"; }
        };
    }

    [SupportedOSPlatform("android34.0")]
    private static async Task SaveAsync()
    {
        var about = new Metadata.Builder().Build();
        var bed = DateTime.Today.AddHours(-1);
        Record night = new SleepSessionRecord.Builder(about, HealthConnectSignals.Instant(bed), HealthConnectSignals.Instant(bed.AddHours(7.5)))
            .SetStages([Stage(0, 4, SleepStageType.SleepingLight), Stage(4, 4.75, SleepStageType.Awake), Stage(4.75, 7.5, SleepStageType.SleepingDeep)]).Build();
        Record walk = new StepsRecord.Builder(about, HealthConnectSignals.Instant(DateTime.Today.AddHours(-12)), HealthConnectSignals.Instant(DateTime.Today.AddHours(-10)), 12_000).Build();
        await HealthConnectSignals.CallAsync<InsertRecordsResponse>((store, answer) => store.InsertRecords([night, walk], Android.App.Application.Context.MainExecutor!, answer));

        SleepSessionRecord.Stage Stage(double from, double to, SleepStageType type) =>
            new(HealthConnectSignals.Instant(bed.AddHours(from)), HealthConnectSignals.Instant(bed.AddHours(to)), type);
    }

    private sealed class Writing : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
            [("android.permission.health.WRITE_SLEEP", true), ("android.permission.health.WRITE_STEPS", true)];
    }
}
#endif
