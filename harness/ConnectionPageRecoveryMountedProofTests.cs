// External mounted-component proof. Import RecoveryUiProof.targets into the existing UITests project.
// Run only this class with Production resources and the coordinator's source/build freeze.
using System.Globalization;
using System.Reflection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using OpenClaw.Connection;
using OpenClaw.Connection.NativeGateway;
using OpenClaw.Shared;
using OpenClawTray.Helpers;
using OpenClawTray.Pages;
using Windows.Foundation;
using Windows.Graphics;
using Xunit.Abstractions;

namespace OpenClaw.Tray.UITests;

/// <summary>
/// Exercises the compiled ConnectionPage, real plan/applicator and native confirmation/status handlers.
/// The manager records requests and supplies typed inputs only. No app startup, package, Gateway,
/// persistence, backup, admission, repair, or producer-side idempotency is exercised.
/// </summary>
[Collection(UICollection.Name)]
[Trait("Category", "ExternalRecoveryComponentProof")]
public sealed class ConnectionPageRecoveryMountedProofTests(UIThreadFixture ui, ITestOutputHelper output)
{
    private const string GatewayId = "component-proof-gateway";
    private const string RecordedId = "0123456789abcdef0123456789abcdef";
    private const string Header = "Why this Gateway cannot start";
    private const string Unknown = "cannot confirm whether this recovery request completed";
    private const string Unconfirmed = "not all recovery and Gateway-start steps were confirmed";
    private const string Coverage = "complete backup coverage could not be verified";
    private const string Unsupported = "does not advertise a supported recovery operation";
    private const string EarlierTarget = "An unfinished recovery from an earlier Gateway package or session is still recorded.";
    private const double GeometryTolerance = 0.5;
    private static readonly NativeGatewayRecoveryCapabilities Supported = new(
        1, RepairOperations: true, PassiveStatus: true, ArtifactPreparation: true, DoctorUpdatePhaseProtocol: 1)
        { PackageVersion = "1.0.0" };
    private static readonly NativeGatewayRecoveryTarget Target = new(
        "component-proof", "not-a-real-sandbox", "1", "1.0.0", @"C:\component-proof\not-an-installation");
    private static readonly NativeGatewayMaintenanceNotice Older = new(
        "older", [new NativeGatewayMaintenanceStore("agent", 25, 44)], "repair");

    [Fact]
    public Task CancelIsTheDefaultAndDoesNotDispatchRecovery()
    {
        var manager = new RecoveryInputs();
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            await InspectReadyRecoveryPanelAsync(window, page);
            var dialog = await OpenConfirmationAsync(window, page);
            using (await OnboardingNativeProof.CaptureAsync(window,
                $"Recovery-Confirmation-{page.ActualTheme}", output,
                ["Check Gateway recovery?", "Continue", "Cancel", "No Gateway restart is requested."],
                channels: new { boundary = "mounted component, no package calls" }, requiredContent: dialog))
            {
                Assert.Equal(ContentDialogButton.Close, dialog.DefaultButton);
            }
            var cancel = await WaitButtonAsync(dialog, button => Equals(button.Content, "Cancel"), "Cancel");
            await UntilAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(page.XamlRoot), cancel),
                "the real dialog's default Cancel focus");
            Assert.Empty(manager.Starts);
            await InvokeDialogAsync(window, dialog, "Cancel");
            // Closed plus a dispatcher drain bounds the ShowAsync continuation; this is not a sleep.
            await ui.YieldToRenderAsync();
            Assert.Empty(manager.Starts);
            Assert.Empty(manager.Queries);
            Assert.Empty(manager.PassiveQueries);
            Assert.True(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await CapturePanelAsync(window, page, manager, "Cancelled", "Check recovery", "Check status");
        });
    }

    [Fact]
    public Task LostAcknowledgmentQueriesTheGeneratedIdWithoutReplayingStart()
    {
        var manager = new RecoveryInputs();
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            await InvokeDialogAsync(window, await OpenConfirmationAsync(window, page), "Continue");
            await UntilAsync(() => manager.Starts.Count == 1, "the confirmed recovery dispatch");
            var dispatched = Assert.Single(manager.Starts);
            Assert.Equal(GatewayId, dispatched.GatewayId);
            Assert.True(Guid.TryParseExact(dispatched.OperationId, "N", out _));
            Assert.False(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            Assert.False(Named<Button>(page, "RecoveryGatewayCheckStatusButton").IsEnabled);

            // An external acknowledgment is lost after recording dispatch, not a fake acceptance policy.
            manager.StartReply.SetException(new TimeoutException("Injected loss of the start acknowledgment."));
            await UntilAsync(() => manager.Queries.Count == 1 && StatusEnabled(page), "same-ID reconciliation");
            Assert.Equal(dispatched, Assert.Single(manager.Queries));
            AssertStatus(page, Unknown);
            Assert.False(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await InvokePageButtonAsync(window, page, "RecoveryGatewayCheckStatus");
            await UntilAsync(() => manager.Queries.Count == 2 && StatusEnabled(page), "explicit same-ID status query");
            Assert.All(manager.Queries, request => Assert.Equal(dispatched, request));
            Assert.Single(manager.Starts);
            Assert.Empty(manager.PassiveQueries);
            AssertStatus(page, Unknown);
            Assert.False(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await CapturePanelAsync(window, page, manager, "LostAcknowledgment", Unknown, "Check status");
        });
    }

    [Fact]
    public Task EarlierTargetBlockExplainsTheKeptRecordWithoutQueryingOrReplaying()
    {
        var manager = new RecoveryInputs();
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            await InvokeDialogAsync(window, await OpenConfirmationAsync(window, page), "Continue");
            await UntilAsync(() => manager.Starts.Count == 1, "the confirmed recovery dispatch");
            var dispatched = Assert.Single(manager.Starts);
            Assert.Equal(GatewayId, dispatched.GatewayId);

            // The package's authoritative start reply: an earlier package/session operation still owns recovery.
            manager.StartReply.SetResult(new NativeGatewayRecoveryOperationResult("blocked", null, "target-changed"));
            await UntilAsync(() => StatusEnabled(page) && Status(page).Contains(EarlierTarget, StringComparison.Ordinal),
                "earlier-target block status");
            AssertStatus(page, "OpenClaw kept it and started no new work.");
            AssertStatus(page, "clawctl collect-logs");
            Assert.DoesNotContain("The package confirmed recovery and Gateway start.", Status(page));
            Assert.Single(manager.Starts);
            Assert.Empty(manager.Queries);
            Assert.Empty(manager.PassiveQueries);
            // Blocked is terminal for this request, so no operation ID stays tracked.
            Assert.True(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await CapturePanelAsync(window, page, manager, "EarlierTargetBlocked", EarlierTarget, "Check recovery", "Check status");
        });
    }

    [Fact]
    public Task CoverageBlockAndEachMissingCompletionReceiptStayUnconfirmed()
    {
        var manager = new RecoveryInputs();
        var cases = new[]
        {
            ("CoverageUnverified", Receipt("blocked", false, false, false, false, "coverage-unverified"), Coverage),
            ("CompletedWithoutBackup", Receipt("completed", false, true, true, true), Unconfirmed),
            ("CompletedWithoutDoctor", Receipt("completed", true, false, true, true), Unconfirmed),
            ("CompletedWithoutAdmission", Receipt("completed", true, true, false, true), Unconfirmed),
            ("CompletedWithoutStart", Receipt("completed", true, true, true, false), Unconfirmed),
        };
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            for (var index = 0; index < cases.Length; index++)
            {
                var (state, receipt, expected) = cases[index];
                manager.PassiveReply = Passive(RecordedId, receipt);
                manager.OperationReply = receipt;
                await InvokePageButtonAsync(window, page, "RecoveryGatewayCheckStatus");
                await UntilAsync(() => manager.PassiveQueries.Count + manager.Queries.Count == index + 1 &&
                    StatusEnabled(page), state);
                AssertStatus(page, expected);
                if (index == 0)
                    Assert.Contains("stopped before Gateway data repair or Gateway start", Status(page));
                Assert.DoesNotContain("The package confirmed recovery and Gateway start.", Status(page));
                // Terminal receipts release the tracked ID, so each check is passive and Start returns.
                Assert.True(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
                Assert.Empty(manager.Starts);
                await CapturePanelAsync(window, page, manager, state, expected, "Check recovery", "Check status");
            }
            Assert.Equal(cases.Length, manager.PassiveQueries.Count);
            Assert.All(manager.PassiveQueries, gateway => Assert.Equal(GatewayId, gateway));
            Assert.Empty(manager.Queries);
        });
    }

    [Fact]
    public Task PassiveIdWithoutAReceiptBlocksStartAndIsUsedForTheNextQuery()
    {
        var manager = new RecoveryInputs { PassiveReply = Passive(RecordedId, null) };
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            await InvokePageButtonAsync(window, page, "RecoveryGatewayCheckStatus");
            await UntilAsync(() => manager.PassiveQueries.Count == 1 && StatusEnabled(page), "passive observation");
            AssertStatus(page, Unknown);
            Assert.False(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await InvokePageButtonAsync(window, page, "RecoveryGatewayCheckStatus");
            await UntilAsync(() => manager.Queries.Count == 1 && StatusEnabled(page), "retained passive operation ID");
            Assert.Equal((GatewayId, RecordedId), Assert.Single(manager.Queries));
            Assert.Single(manager.PassiveQueries);
            Assert.Empty(manager.Starts);
            AssertStatus(page, Unknown);
            Assert.False(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
            await CapturePanelAsync(window, page, manager, "PassiveIdOnly", Unknown, "Check status");
        });
    }

    [Fact]
    public async Task NewerUnknownAndUnsupportedInputsDoNotExposeRecoveryStart()
    {
        var cases = new (string Name, NativeGatewayMaintenanceNotice Notice,
            NativeGatewayRecoveryCapabilities? Capabilities, bool ShowStatus)[]
        {
            ("NewerData", new("newer", [new("agent", 45, 44)], "upgrade"), Supported, true),
            ("UnknownData", new("unknown", [], "diagnostics"), Supported, true),
            ("UnknownCapabilityVersion", Older, Supported with { Version = 2 }, false),
            ("NoRepairCapability", Older, Supported with { RepairOperations = false }, true),
            ("UnsupportedDoctorProtocol", Older, Supported with { DoctorUpdatePhaseProtocol = 2 }, true),
            ("NoRecoveryContract", Older, null, false),
        };
        foreach (var item in cases)
        {
            var manager = new RecoveryInputs();
            await WithPageAsync(item.Notice, item.Capabilities, manager, async (window, page) =>
            {
                var start = Named<Button>(page, "RecoveryGatewayStartButton");
                Assert.Equal(Visibility.Collapsed, start.Visibility);
                Assert.False(start.IsEnabled);
                var status = Named<Button>(page, "RecoveryGatewayCheckStatusButton");
                Assert.Equal(item.ShowStatus ? Visibility.Visible : Visibility.Collapsed, status.Visibility);
                Assert.Equal(item.ShowStatus, status.IsEnabled);
                AssertStatus(page, Unsupported);
                Assert.Empty(manager.Starts);
                Assert.Empty(manager.Queries);
                Assert.Empty(manager.PassiveQueries);
                await CapturePanelAsync(window, page, manager, item.Name, Unsupported);
            });
        }
    }

    [Fact]
    public Task OlderStoredSchemaMustNotBeDescribedAsAnOlderGatewayPackage()
    {
        var manager = new RecoveryInputs();
        return WithPageAsync(Older, Supported, manager, async (window, page) =>
        {
            // Producer: userVersion 25 < current 44 => older-schema => direction older/action repair.
            // Version 1 takes a different media-migration route and is deliberately not used here.
            await CapturePanelAsync(window, page, manager, "OlderSchemaGuidance", "Check recovery", "Check status");
            var guidance = BulletText(page);
            Assert.False(guidance.Contains("Gateway package is older than the stored data", StringComparison.OrdinalIgnoreCase),
                $"Confirmed producer semantics: found schema 25 is older than supported schema 44. " +
                $"The mounted English guidance reverses that relation: {guidance}");
            Assert.Contains("The stored data schema is older than this Gateway package expects.", guidance);
        });
    }

    private async Task InspectReadyRecoveryPanelAsync(Window window, ConnectionPage page)
    {
        // Local run: WinApp CLI is not installed on this host, so the ready state is asserted in-process only.
        await RevealPanelAsync(page);
        await WaitButtonAsync(page, button => AutomationProperties.GetAutomationId(button) == "RecoveryGatewayStart",
            "ready recovery Start control");
        Assert.True(Named<Button>(page, "RecoveryGatewayStartButton").IsEnabled);
        Assert.Empty(Dialogs(page));
        OnboardingNativeProof.AssertOwned(window);
    }

    private Task WithPageAsync(NativeGatewayMaintenanceNotice notice, NativeGatewayRecoveryCapabilities? capabilities,
        RecoveryInputs manager, Func<Window, ConnectionPage, Task> test) => ui.RunOnUIAsync(async () =>
    {
        Assert.True(ui.UsesProductionResources, "Use OPENCLAW_UI_TEST_RESOURCE_PROFILE=Production.");
        OnboardingNativeProof.AssertIsolatedRoots();
        _ = OnboardingNativeProof.RequireProofDirectory();
        OnboardingNativeProof.AssertSourceUnchanged();
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("OPENCLAW_VISUAL_TEST"));
        var oldCulture = CultureInfo.CurrentCulture;
        var oldUiCulture = CultureInfo.CurrentUICulture;
        var oldLanguage = LocalizationHelper.CurrentLanguage;
        Window? window = null;
        ConnectionPage? page = null;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            LocalizationHelper.SetLanguageOverride("en-US");
            var snapshot = new GatewayConnectionSnapshot
            {
                OverallState = OverallConnectionState.Error, OperatorState = RoleConnectionState.Error,
                GatewayId = GatewayId, GatewayUrl = "wss://component-proof.invalid",
                GatewayMaintenance = notice, GatewayRecoveryCapabilities = capabilities,
            };
            var plan = ConnectionPagePlan.Build(snapshot,
                new GatewayRecord { Id = GatewayId, Url = snapshot.GatewayUrl! },
                self: null, settings: null, savedGatewayCount: 1);
            page = new ConnectionPage { Language = "en-US" };
            // The only reflection boundary: ApplyPlan and the fields its normal caller establishes.
            // Initialize/RefreshFromSnapshot require the real App singleton and are NOT exercised.
            Seed(page, "_connectionManager", manager);
            Seed(page, "_lastSnapshot", snapshot);
            Seed(page, "_currentPlan", plan);
            Seed(page, "_nativeGatewayRecoveryGatewayId", plan.RelevantGatewayId);
            var apply = typeof(ConnectionPage).GetMethod("ApplyPlan", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(nameof(ConnectionPage), "ApplyPlan");
            apply.Invoke(page, [plan]);
            var root = new Grid();
            root.Children.Add(page);
            window = OnboardingNativeProof.CreateWindow(() => new Window
                { Title = "Connection recovery component proof", Content = root });
            var work = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            const int frameInset = 12;
            window.AppWindow.MoveAndResize(new RectInt32(work.X + frameInset, work.Y + frameInset,
                work.Width - 2 * frameInset, work.Height - 2 * frameInset));
            OnboardingNativeProof.ActivateOwned(window);
            await UntilAsync(() => page.IsLoaded && page.XamlRoot is not null, "compiled ConnectionPage Loaded");
            await OnboardingNativeProof.ApplyThemeSurfaceAsync(root,
                Application.Current.RequestedTheme == ApplicationTheme.Dark ? ElementTheme.Dark : ElementTheme.Light);
            Assert.Equal("Check recovery", Named<Button>(page, "RecoveryGatewayStartButton").Content);
            Assert.Equal("Check status", Named<Button>(page, "RecoveryGatewayCheckStatusButton").Content);
            Assert.Equal("RecoveryGatewayMaintenanceStatus",
                AutomationProperties.GetAutomationId(Named<TextBlock>(page, "RecoveryGatewayMaintenanceStatusText")));
            await test(window, page);
        }
        finally
        {
            try
            {
                manager.StartReply.TrySetResult(new("unknown", null, "worker-unconfirmed"));
                if (page?.XamlRoot is not null)
                {
                    foreach (var dialog in Dialogs(page).ToArray()) dialog.Hide();
                    if (manager.Starts.Count > 0)
                        await UntilAsync(() => StatusEnabled(page), "in-memory dispatch cleanup");
                }
            }
            finally
            {
                if (window is not null) { window.Content = null; window.Close(); }
                LocalizationHelper.SetLanguageOverride(oldLanguage);
                CultureInfo.CurrentCulture = oldCulture;
                CultureInfo.CurrentUICulture = oldUiCulture;
                OnboardingNativeProof.AssertSourceUnchanged();
            }
        }
    });

    private static void Seed(ConnectionPage page, string name, object? value) =>
        (typeof(ConnectionPage).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(ConnectionPage), name)).SetValue(page, value);

    private static T Named<T>(ConnectionPage page, string name) where T : FrameworkElement =>
        Assert.IsType<T>(page.FindName(name));
    private static string Status(ConnectionPage page) => Named<TextBlock>(page, "RecoveryGatewayMaintenanceStatusText").Text;
    private static bool StatusEnabled(ConnectionPage page) => Named<Button>(page, "RecoveryGatewayCheckStatusButton").IsEnabled;
    private static void AssertStatus(ConnectionPage page, string expected) => Assert.Contains(expected, Status(page));
    private static string BulletText(ConnectionPage page) => string.Join(" ",
        TestSupport.FindDescendants<TextBlock>(Named<StackPanel>(page, "RecoveryBulletsPanel")).Select(text => text.Text));
    private static Task UntilAsync(Func<bool> predicate, string description) =>
        TestSupport.WaitForRenderedConditionAsync(predicate, description);

    private static async Task<Button> WaitButtonAsync(DependencyObject root, Func<Button, bool> matches, string description)
    {
        Button? button = null;
        await UntilAsync(() => (button = TestSupport.FindDescendants<Button>(root)
            .FirstOrDefault(candidate => matches(candidate) && candidate.IsLoaded &&
                candidate.IsEnabled && candidate.Visibility == Visibility.Visible)) is not null, description);
        return button!;
    }

    private static IEnumerable<ContentDialog> Dialogs(ConnectionPage page) =>
        VisualTreeHelper.GetOpenPopupsForXamlRoot(page.XamlRoot).Where(popup => popup.IsOpen && popup.Child is not null)
            .SelectMany(popup => popup.Child is ContentDialog dialog
                ? new[] { dialog } : TestSupport.FindDescendants<ContentDialog>(popup.Child));

    private static async Task InvokePageButtonAsync(Window window, ConnectionPage page, string id)
    {
        await RevealPanelAsync(page);
        var button = await WaitButtonAsync(page, candidate => AutomationProperties.GetAutomationId(candidate) == id, id);
        OnboardingNativeProof.AssertFullyVisible(button, Assert.IsType<ScrollViewer>(page.Content));
        OnboardingNativeProof.InvokeButton(window, button);
    }

    private static async Task<ContentDialog> OpenConfirmationAsync(Window window, ConnectionPage page)
    {
        await InvokePageButtonAsync(window, page, "RecoveryGatewayStart");
        ContentDialog? dialog = null;
        await UntilAsync(() => (dialog = Dialogs(page).SingleOrDefault()) is { IsLoaded: true }, "real recovery ContentDialog");
        var primary = await WaitButtonAsync(dialog!, button => Equals(button.Content, "Continue"), "confirmation Continue button");
        await WaitButtonAsync(dialog!, button => Equals(button.Content, "Cancel"), "confirmation Cancel button");
        var root = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
        await StableBoundsAsync(dialog!, root);
        await StableBoundsAsync(primary, root);
        return dialog!;
    }

    private static async Task InvokeDialogAsync(Window window, ContentDialog dialog, string label)
    {
        var button = await WaitButtonAsync(dialog, candidate => Equals(candidate.Content, label), label);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Closed(ContentDialog sender, ContentDialogClosedEventArgs args) => closed.TrySetResult();
        dialog.Closed += Closed;
        try
        {
            OnboardingNativeProof.InvokeButton(window, button);
            await closed.Task.WaitAsync(TestSupport.RenderedConditionTimeout);
        }
        finally { dialog.Closed -= Closed; }
    }

    private static async Task RevealPanelAsync(ConnectionPage page)
    {
        var panel = Named<StackPanel>(page, "RecoveryPanel");
        await UntilAsync(() => panel.IsLoaded && panel.Visibility == Visibility.Visible, "recovery panel Loaded");
        panel.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0.5 });
        page.UpdateLayout();
        var viewport = Assert.IsType<ScrollViewer>(page.Content);
        await StableBoundsAsync(panel, viewport);
        OnboardingNativeProof.AssertFullyVisible(panel, viewport);
    }

    private static async Task StableBoundsAsync(FrameworkElement content, FrameworkElement viewport)
    {
        Rect? previous = null;
        Size? previousViewport = null;
        await UntilAsync(() =>
        {
            if (!content.IsLoaded || content.XamlRoot is null || !ReferenceEquals(content.XamlRoot, viewport.XamlRoot))
            {
                previous = null;
                return false;
            }
            var bounds = content.TransformToVisual(viewport).TransformBounds(new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            var size = viewport is ScrollViewer scroll
                ? new Size(scroll.ViewportWidth, scroll.ViewportHeight)
                : new Size(viewport.ActualWidth, viewport.ActualHeight);
            var stable = previous is { } last && Math.Abs(bounds.X - last.X) <= GeometryTolerance &&
                Math.Abs(bounds.Y - last.Y) <= GeometryTolerance && Math.Abs(bounds.Width - last.Width) <= GeometryTolerance &&
                Math.Abs(bounds.Height - last.Height) <= GeometryTolerance &&
                previousViewport is { } previousSize && Math.Abs(size.Width - previousSize.Width) <= GeometryTolerance &&
                Math.Abs(size.Height - previousSize.Height) <= GeometryTolerance;
            previous = bounds;
            previousViewport = size;
            return stable && bounds.Width > 0 && bounds.Height > 0 &&
                bounds.X >= -GeometryTolerance && bounds.Y >= -GeometryTolerance &&
                bounds.Right <= size.Width + GeometryTolerance && bounds.Bottom <= size.Height + GeometryTolerance;
        }, "consecutive stable native content bounds");
    }

    private async Task CapturePanelAsync(Window window, ConnectionPage page, RecoveryInputs manager, string state,
        params string[] expectedLabels)
    {
        await RevealPanelAsync(page);
        OnboardingNativeProof.ActivateOwned(window);
        using var frame = await OnboardingNativeProof.CaptureAsync(window,
            $"Recovery-{state}-{page.ActualTheme}", output, [Header, .. expectedLabels],
            channels: new
            {
                boundary = "mounted ConnectionPage with typed external inputs, no real Gateway",
                scenario = state, status = Status(page), guidance = BulletText(page),
                starts = manager.Starts.Select(request => new { request.GatewayId, request.OperationId }).ToArray(),
                queries = manager.Queries.Select(request => new { request.GatewayId, request.OperationId }).ToArray(),
                passiveQueries = manager.PassiveQueries.ToArray(),
            },
            requiredContent: Named<StackPanel>(page, "RecoveryPanel"));
    }

    private static NativeGatewayRecoveryOperationResult Receipt(string outcome,
        bool backup, bool doctor, bool admission, bool start, string? reason = null) =>
        new(outcome, new NativeGatewayRecoveryOperation(
            RecordedId, Target, "finished", outcome, Restart: false, StartRevoked: false,
            BackupVerified: backup, DoctorCompleted: doctor, AdmissionConfirmed: admission, StartConfirmed: start,
            Reason: reason), reason);

    private static NativeGatewayPassiveStatus Passive(string operationId, NativeGatewayRecoveryOperationResult? operation) =>
        new(Target, ExpectedRunning: false, SessionState: "recorded", GatewayState: "not-recorded",
            Observation: "observed", Reason: null, OperationId: operationId, Operation: operation, RecoveryCapabilities: Supported);

    // No reconciliation, deduplication, persistence, target validation, or lifecycle policy lives here.
    private sealed class RecoveryInputs : IGatewayConnectionManager
    {
        internal List<(string GatewayId, string OperationId)> Starts { get; } = [];
        internal List<(string GatewayId, string OperationId)> Queries { get; } = [];
        internal List<string> PassiveQueries { get; } = [];
        internal TaskCompletionSource<NativeGatewayRecoveryOperationResult?> StartReply { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal NativeGatewayRecoveryOperationResult? OperationReply { get; set; } = new("unknown", null, "worker-unconfirmed");
        internal NativeGatewayPassiveStatus? PassiveReply { get; set; }

        public Task<NativeGatewayRecoveryOperationResult?> StartNativeGatewayRecoveryOperationAsync(
            string gatewayId, string operationId, CancellationToken cancellationToken = default)
        {
            Starts.Add((gatewayId, operationId));
            return StartReply.Task;
        }

        public Task<NativeGatewayRecoveryOperationResult?> GetNativeGatewayRecoveryOperationAsync(
            string gatewayId, string operationId, CancellationToken cancellationToken = default)
        {
            Queries.Add((gatewayId, operationId));
            return Task.FromResult(OperationReply);
        }

        public Task<NativeGatewayPassiveStatus?> GetNativeGatewayRecoveryStatusAsync(
            string gatewayId, CancellationToken cancellationToken = default)
        {
            PassiveQueries.Add(gatewayId);
            return Task.FromResult(PassiveReply);
        }

        private static Exception OutsideBoundary() => new InvalidOperationException("Only recovery calls belong to this mounted proof.");
        public GatewayConnectionSnapshot CurrentSnapshot => throw OutsideBoundary();
        public string? ActiveGatewayUrl => throw OutsideBoundary();
        public IOperatorGatewayClient? OperatorClient => throw OutsideBoundary();
        public ConnectionDiagnostics Diagnostics => throw OutsideBoundary();
        public bool IsManualGatewayLifecycleInProgress => throw OutsideBoundary();
        public event EventHandler<GatewayConnectionSnapshot> StateChanged { add => throw OutsideBoundary(); remove => throw OutsideBoundary(); }
        public event EventHandler<ConnectionDiagnosticEvent> DiagnosticEvent { add => throw OutsideBoundary(); remove => throw OutsideBoundary(); }
        public event EventHandler<OperatorClientChangedEventArgs> OperatorClientChanged { add => throw OutsideBoundary(); remove => throw OutsideBoundary(); }
        public Task ConnectAsync(string? gatewayId = null) => throw OutsideBoundary();
        public Task ConnectNodeOnlyAsync(string? gatewayId = null) => throw OutsideBoundary();
        public Task DisconnectAsync() => throw OutsideBoundary();
        public Task DisconnectByUserAsync(string? gatewayId = null) => throw OutsideBoundary();
        public Task ReconnectAsync() => throw OutsideBoundary();
        public Task<bool> ReconnectIfCurrentAsync(string gatewayId, CancellationToken cancellationToken = default) => throw OutsideBoundary();
        public Task<bool> RecoverSshTunnelAsync(SshTunnelExit tunnelExit) => throw OutsideBoundary();
        public Task SwitchGatewayAsync(string gatewayId) => throw OutsideBoundary();
        public void SetGatewayConnectionIntent(string gatewayId, bool shouldBeConnected) => throw OutsideBoundary();
        public bool IsAutomaticReconnectAllowed(string gatewayId) => throw OutsideBoundary();
        public Task<IDisposable> BeginManualGatewayLifecycleOperationAsync(CancellationToken cancellationToken = default) => throw OutsideBoundary();
        public Task EnsureNodeConnectedAsync(CancellationToken cancellationToken = default) => throw OutsideBoundary();
        public Task<SetupCodeResult> ApplySetupCodeAsync(string setupCode, SshTunnelConfig? sshTunnel = null) => throw OutsideBoundary();
        public Task<SetupCodeResult> ConnectWithSharedTokenAsync(string gatewayUrl, string token, SshTunnelConfig? sshTunnel = null) => throw OutsideBoundary();
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
