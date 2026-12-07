using System.Runtime.Versioning;
using Android.App;
using Android.Content.PM;
using Android.Health.Connect;
using Android.Health.Connect.ChangeLog;
using Android.Health.Connect.DataTypes;
using Android.OS;
using Java.Util.Concurrent;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using HealthRecord = Android.Health.Connect.DataTypes.Record;
using JavaInstant = Java.Time.Instant;

namespace Neapnote.App;

/// <summary>
/// Health Connect through the platform API: Android 14+ only, read only, foreground only. Below 14
/// it reports <see cref="HealthAvailability.NotSupported"/> and touches no API (CA1416 enforces the guard).
/// </summary>
internal sealed class AndroidHealthDataSource(Microsoft.Extensions.Logging.ILogger<AndroidHealthDataSource> logger)
    : IHealthDataSource
{
    private readonly Microsoft.Extensions.Logging.ILogger _logger = logger;

    /// <summary>
    /// Records per page. Every record is a Java object with its .NET peer; smaller pages keep fewer of them alive at
    /// once (thousands of heart-rate records made the app sluggish on the test device).
    /// </summary>
    private const int PageSize = 1000;

    /// <summary>The read permission per kind; the manifest declares exactly these (CheckReleaseManifest).</summary>
    internal static readonly IReadOnlyDictionary<HealthDataKind, string> Permissions = new Dictionary<HealthDataKind, string>
    {
        [HealthDataKind.SleepSession] = "android.permission.health.READ_SLEEP",
        [HealthDataKind.Steps] = "android.permission.health.READ_STEPS",
        [HealthDataKind.ExerciseSession] = "android.permission.health.READ_EXERCISE",
        [HealthDataKind.Distance] = "android.permission.health.READ_DISTANCE",
        [HealthDataKind.ElevationGained] = "android.permission.health.READ_ELEVATION_GAINED",
        [HealthDataKind.FloorsClimbed] = "android.permission.health.READ_FLOORS_CLIMBED",
        [HealthDataKind.ActiveCaloriesBurned] = "android.permission.health.READ_ACTIVE_CALORIES_BURNED",
        [HealthDataKind.WheelchairPushes] = "android.permission.health.READ_WHEELCHAIR_PUSHES",
        [HealthDataKind.HeartRate] = "android.permission.health.READ_HEART_RATE",
        [HealthDataKind.RestingHeartRate] = "android.permission.health.READ_RESTING_HEART_RATE",
        [HealthDataKind.HeartRateVariabilityRmssd] = "android.permission.health.READ_HEART_RATE_VARIABILITY",
        [HealthDataKind.Nutrition] = "android.permission.health.READ_NUTRITION",
        [HealthDataKind.Hydration] = "android.permission.health.READ_HYDRATION",
    };

    private readonly Android.Content.Context _context = Android.App.Application.Context;
    private readonly Lazy<IExecutor> _executor = new(() => Executors.NewSingleThreadExecutor()!);

    public HealthAvailability Availability =>
        OperatingSystem.IsAndroidVersionAtLeast(34) && Manager() is not null
            ? HealthAvailability.Available
            : HealthAvailability.NotSupported;

    public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Granted());

    public async Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
        CancellationToken cancellationToken = default)
    {
        if (Availability != HealthAvailability.Available)
        {
            return new HashSet<HealthDataKind>();
        }

        var missing = kinds.Where(k => !IsGranted(k)).Select(k => Permissions[k]).ToArray();
        if (missing.Length > 0)
        {
            await HealthPermissionRequest.RequestAsync(missing);
        }

        return Granted();
    }

    public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default)
    {
        var manager = RequireManager(kind);
        return OperatingSystem.IsAndroidVersionAtLeast(34)
            ? Platform.GetChangesTokenAsync(manager, _executor.Value, kind)
            : throw new HealthSourceException(HealthSourceFailure.Unavailable);
    }

    public Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        string? pageToken, CancellationToken cancellationToken = default)
    {
        var manager = RequireManager(kind);
        return OperatingSystem.IsAndroidVersionAtLeast(34)
            ? Platform.ReadAsync(manager, _executor.Value, kind, fromUtc, toUtc, pageToken, () => IsGranted(kind))
            : throw new HealthSourceException(HealthSourceFailure.Unavailable);
    }

    public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
        CancellationToken cancellationToken = default)
    {
        var manager = RequireManager(kind);
        return OperatingSystem.IsAndroidVersionAtLeast(34)
            ? Platform.GetChangesAsync(manager, _executor.Value, kind, token, () => IsGranted(kind))
            : throw new HealthSourceException(HealthSourceFailure.Unavailable);
    }

    /// <summary>
    /// Opens Health Connect's start page; "App permissions" there is one tap away. The page for the permissions of one
    /// app (<c>MANAGE_HEALTH_PERMISSIONS</c>) is not open to other apps and crashed the app on the test device.
    /// Every failure is caught: this runs on the main thread.
    /// </summary>
    public Task OpenSettingsAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            return Task.CompletedTask;
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                // HealthConnectManager.ACTION_HEALTH_HOME_SETTINGS, spelled out: the analyzer does not follow the
                // version check into the lambda.
                var intent = new Android.Content.Intent("android.health.connect.action.HEALTH_HOME_SETTINGS")
                    .AddFlags(Android.Content.ActivityFlags.NewTask);
                _context.StartActivity(intent);
            }
            catch (Exception ex) when (ex is Java.Lang.Throwable)
            {
                HealthHostLog.OpenSettingsFailed(_logger, ex.GetType().Name);
            }
        });
        return Task.CompletedTask;
    }

    /// <summary>
    /// <c>Context.revokeSelfPermissionsOnKill</c> (API 33) with every health permission of the manifest, like androidx
    /// <c>revokeAllPermissions()</c>: Android takes them back once the app is no longer in the foreground and its
    /// process ends. Every failure is caught and logged by type only.
    /// </summary>
    public Task RevokeAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            return Task.CompletedTask;
        }

        try
        {
            _context.RevokeSelfPermissionsOnKill(Permissions.Values.ToList());
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable)
        {
            HealthHostLog.RevokeFailed(_logger, ex.GetType().Name);
        }

        return Task.CompletedTask;
    }

    /// <summary>The app label; visible thanks to <c>&lt;queries&gt;</c> for apps with a Health Connect connection.</summary>
    public string? GetSourceName(string origin)
    {
        try
        {
            var pm = _context.PackageManager!;
            var info = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? pm.GetApplicationInfo(origin, PackageManager.ApplicationInfoFlags.Of(0))
                : pm.GetApplicationInfo(origin, 0);
            return pm.GetApplicationLabel(info)?.ToString();
        }
        catch (PackageManager.NameNotFoundException)
        {
            return null;
        }
    }

    private IReadOnlySet<HealthDataKind> Granted() =>
        Availability == HealthAvailability.Available
            ? HealthKinds.All.Where(IsGranted).ToHashSet()
            : new HashSet<HealthDataKind>();

    private bool IsGranted(HealthDataKind kind) =>
        _context.CheckSelfPermission(Permissions[kind]) == Permission.Granted;

    private Java.Lang.Object? Manager() =>
        OperatingSystem.IsAndroidVersionAtLeast(34)
            ? _context.GetSystemService(Java.Lang.Class.FromType(typeof(HealthConnectManager)))
            : null;

    private Java.Lang.Object RequireManager(HealthDataKind kind)
    {
        if (Manager() is not { } manager)
        {
            throw new HealthSourceException(HealthSourceFailure.Unavailable);
        }

        if (!IsGranted(kind))
        {
            throw new HealthSourceException(HealthSourceFailure.PermissionMissing);
        }

        return manager;
    }

    /// <summary>Everything that touches the platform API; the type is only reachable behind the version check.</summary>
    [SupportedOSPlatform("android34.0")]
    private static class Platform
    {
        public static async Task<string> GetChangesTokenAsync(Java.Lang.Object manager, IExecutor executor,
            HealthDataKind kind)
        {
            var request = new ChangeLogTokenRequest.Builder().AddRecordType(RecordClass(kind))!.Build();
            var response = await Call<ChangeLogTokenResponse>(
                cb => ((HealthConnectManager)manager).GetChangeLogToken(request, executor, cb), () => true);
            return response.Token;
        }

        public static async Task<HealthPage> ReadAsync(Java.Lang.Object manager, IExecutor executor,
            HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc, string? pageToken, Func<bool> granted)
        {
            var filter = new TimeInstantRangeFilter.Builder()
                .SetStartTime(ToInstant(fromUtc))!
                .SetEndTime(ToInstant(toUtc))!
                .Build();
            var builder = new ReadRecordsRequestUsingFilters.Builder(RecordClass(kind))
                .SetTimeRangeFilter(filter)!
                .SetPageSize(PageSize)!;
            if (pageToken is not null && long.TryParse(pageToken, out var token))
            {
                builder.SetPageToken(token);
            }

            using var request = builder.Build();
            using var response = await Call<ReadRecordsResponse>(
                cb => ((HealthConnectManager)manager).ReadRecords(request, executor, cb), granted);
            var samples = HealthRecordMapper.ToSamples(kind, response.Records);
            var next = response.NextPageToken;
            return new HealthPage(samples, next < 0 ? null : next.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static async Task<HealthChanges> GetChangesAsync(Java.Lang.Object manager, IExecutor executor,
            HealthDataKind kind, string token, Func<bool> granted)
        {
            using var request = new ChangeLogsRequest.Builder(token).SetPageSize(PageSize)!.Build();
            ChangeLogsResponse response;
            try
            {
                response = await Call<ChangeLogsResponse>(
                    cb => ((HealthConnectManager)manager).GetChangeLogs(request, executor, cb), granted);
            }
            catch (HealthSourceException ex) when (ex.Failure == HealthSourceFailure.Other
                && ex.ErrorType == nameof(HealthConnectExceptionErrorReason.InvalidArgument))
            {
                // Health Connect rejects an expired (or otherwise unknown) token as an invalid argument; a full
                // import is the safe answer in both cases.
                throw new HealthSourceException(HealthSourceFailure.TokenExpired, ex.ErrorType);
            }

            using (response)
            {
                using var recordClass = RecordClass(kind);
                var upserts = HealthRecordMapper.ToSamples(kind, response.UpsertedRecords, recordClass);
                var deleted = new List<string>();
                foreach (var log in response.DeletedLogs)
                {
                    using (log)
                    {
                        deleted.Add(log.DeletedRecordId);
                    }
                }

                return new HealthChanges(upserts, deleted, response.NextChangesToken, response.HasMorePages);
            }
        }

        private static Java.Lang.Class RecordClass(HealthDataKind kind) => Java.Lang.Class.FromType(kind switch
        {
            HealthDataKind.SleepSession => typeof(SleepSessionRecord),
            HealthDataKind.Steps => typeof(StepsRecord),
            HealthDataKind.ExerciseSession => typeof(ExerciseSessionRecord),
            HealthDataKind.Distance => typeof(DistanceRecord),
            HealthDataKind.ElevationGained => typeof(ElevationGainedRecord),
            HealthDataKind.FloorsClimbed => typeof(FloorsClimbedRecord),
            HealthDataKind.ActiveCaloriesBurned => typeof(ActiveCaloriesBurnedRecord),
            HealthDataKind.WheelchairPushes => typeof(WheelchairPushesRecord),
            HealthDataKind.HeartRate => typeof(HeartRateRecord),
            HealthDataKind.RestingHeartRate => typeof(RestingHeartRateRecord),
            HealthDataKind.HeartRateVariabilityRmssd => typeof(HeartRateVariabilityRmssdRecord),
            HealthDataKind.Nutrition => typeof(NutritionRecord),
            HealthDataKind.Hydration => typeof(HydrationRecord),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        });

        private static JavaInstant ToInstant(DateTimeOffset value) =>
            JavaInstant.OfEpochMilli(value.ToUnixTimeMilliseconds())!;

        /// <summary>
        /// Bridges a platform callback to a task. Errors become <see cref="HealthSourceException"/> with only the
        /// error code or type name; the message of the Java exception is never kept (it may name data).
        /// </summary>
        private static Task<T> Call<T>(Action<IOutcomeReceiver> start, Func<bool> granted) where T : Java.Lang.Object
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                start(new Receiver<T>(tcs, granted));
            }
            catch (Java.Lang.SecurityException)
            {
                tcs.TrySetException(new HealthSourceException(
                    granted() ? HealthSourceFailure.NotForeground : HealthSourceFailure.PermissionMissing,
                    nameof(Java.Lang.SecurityException)));
            }
            catch (Exception ex) when (ex is Java.Lang.Throwable)
            {
                tcs.TrySetException(new HealthSourceException(HealthSourceFailure.Other, ex.GetType().Name));
            }

            return tcs.Task;
        }

        private sealed class Receiver<T>(TaskCompletionSource<T> tcs, Func<bool> granted)
            : Java.Lang.Object, IOutcomeReceiver where T : Java.Lang.Object
        {
            public void OnResult(Java.Lang.Object? result)
            {
                if (result is null)
                {
                    tcs.TrySetException(new HealthSourceException(HealthSourceFailure.Other, "NullResult"));
                    return;
                }

                tcs.TrySetResult(Android.Runtime.Extensions.JavaCast<T>(result));
            }

            public void OnError(Java.Lang.Object error)
            {
                var reason = Android.Runtime.Extensions.JavaCast<HealthConnectException>(error)?.ErrorCode;
                var failure = reason switch
                {
                    HealthConnectExceptionErrorReason.RateLimitExceeded => HealthSourceFailure.RateLimited,
                    // Without the permission, or (still granted) reading from the background.
                    HealthConnectExceptionErrorReason.Security => granted()
                        ? HealthSourceFailure.NotForeground
                        : HealthSourceFailure.PermissionMissing,
                    HealthConnectExceptionErrorReason.Remote or HealthConnectExceptionErrorReason.Io
                        or HealthConnectExceptionErrorReason.DataSyncInProgress
                        or HealthConnectExceptionErrorReason.UnsupportedOperation => HealthSourceFailure.Unavailable,
                    _ => HealthSourceFailure.Other,
                };
                tcs.TrySetException(new HealthSourceException(failure, reason?.ToString() ?? "Unknown"));
            }
        }
    }
}
