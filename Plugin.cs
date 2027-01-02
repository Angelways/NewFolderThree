using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Runtime;
using FFXIVClientStructs.Expansion;
using NewFolderThree.UI;
using OmenTools;
using OmenTools.OmenService;

namespace NewFolderThree;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commandManager;
    private readonly IFramework _framework;
    private readonly WindowSystem _windows = new(ProductIdentity.InternalName);
    private readonly Configuration _configuration;
    private readonly INewFolder3AccessGate _accessGate;
    private readonly CommunityEvidenceCollector? _communityEvidenceCollector;
    private readonly CommunityUsageTelemetryCollector? _usageTelemetryCollector;
    private readonly CommunityLongRunLogCollector? _longRunLogCollector;
    private readonly FsdApplication _application;
    private readonly YAxisAdjustController _yAxis;
    private readonly DeepDungeonSpeedController _potdSpeed;
    private readonly DeepDungeonMovementController _movement;
    private readonly PotdMachinistActionBlocker _potdActionBlocker;
    private readonly DeepDungeonMachinistRotation _machinistRotation;
    private readonly DeepDungeonBlackMageRotation _blackMageRotation;
    private readonly AutoFoodController _autoFood;
    private readonly CombatRecovery _combatRecovery;
    private readonly ReconnectController _reconnect;
    private readonly PixelFonts _pixelFonts;
    private readonly PixelTheme _pixelTheme;
    private readonly FsdWindow _window;
    private readonly FsdCompactWindow _compactWindow;
    private bool _disposed;

    public string Name => ProductIdentity.DisplayName;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IPluginLog pluginLog,
        IObjectTable objectTable,
        IPartyList partyList,
        ISigScanner sigScanner,
        IClientState clientState,
        ICondition conditions,
        ITargetManager targets,
        IGameInteropProvider interop,
        IPlayerState playerState,
        IGameGui gameGui,
        IDataManager gameData,
        IJobGauges jobGauges,
        ITextureProvider textureProvider)
    {
        _pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));
        _commandManager = commandManager ?? throw new ArgumentNullException(nameof(commandManager));
        _framework = framework ?? throw new ArgumentNullException(nameof(framework));

        CommunityEvidenceCollector? communityEvidenceCollector = null;
        CommunityUsageTelemetryCollector? usageTelemetryCollector = null;
        CommunityLongRunLogCollector? longRunLogCollector = null;
        FsdApplication? application = null;
        YAxisAdjustController? yAxis = null;
        DeepDungeonSpeedController? potdSpeed = null;
        DeepDungeonMovementController? movement = null;
        PotdMachinistActionBlocker? potdActionBlocker = null;
        DeepDungeonMachinistRotation? machinistRotation = null;
        DeepDungeonBlackMageRotation? blackMageRotation = null;
        AutoFoodController? autoFood = null;
        CombatRecovery? combatRecovery = null;
        ReconnectController? reconnect = null;
        PixelFonts? pixelFonts = null;
        PixelTheme? pixelTheme = null;
        var omenInitialized = false;
        var nativeInteropInitialized = false;
        var commandRegistered = false;
        var drawSubscribed = false;
        var configSubscribed = false;
        var frameworkSubscribed = false;

        try
        {
            // ItemSourceManager is unrelated to FSD and starts a raw background build that
            // cannot be cancelled during constructor rollback.
            DService.Init(
                pluginInterface,
                static () => new DServiceInitOptions()
                    .Disable<ItemSourceManager>()
                    .Disable<LogMessageManager>()
                    .Disable<TargetManager>()
                    .Disable<UseActionManager>());
            omenInitialized = true;
            nativeInteropInitialized = true;
            ExpansionInterop.Init(sigScanner.SearchBase, out var unresolvedAddresses);
            if (unresolvedAddresses.Count != 0)
                throw new InvalidOperationException($"Unresolved native addresses: {string.Join(", ", unresolvedAddresses)}");

            var savedConfiguration = pluginInterface.GetPluginConfig() as Configuration;
            var configuration = savedConfiguration ?? new Configuration();
            configuration.Initialize(pluginInterface);
            _configuration = configuration;
            Directory.CreateDirectory(pluginInterface.GetPluginConfigDirectory());
            DeleteLegacyRejectedUploads(pluginInterface.GetPluginConfigDirectory(), pluginLog);
            _accessGate = NewFolder3BuildProfile.CreateAccessGate(pluginInterface, pluginLog);

            string hostVersion = typeof(Plugin).Assembly.GetName().Version?.ToString()
                ?? throw new InvalidOperationException("Standalone host version is unavailable.");

            NewFolder3BuildCapabilities capabilities = NewFolder3BuildProfile.Capabilities;
            if (!string.IsNullOrWhiteSpace(capabilities.CatalogSigningKeyId) &&
                !string.IsNullOrWhiteSpace(capabilities.CatalogSigningPublicKeySpkiBase64))
            {
                DetailedMapCatalogTrust.RegisterTrustedKey(
                    capabilities.CatalogSigningKeyId,
                    capabilities.CatalogSigningPublicKeySpkiBase64);
            }
            string? installationToken = null;
            if (capabilities.CommunityEvidenceEndpoint != null ||
                capabilities.UsageTelemetryEndpoint != null ||
                capabilities.LongRunLogEndpoint != null)
            {
                installationToken =
                    configuration.GetOrCreateCommunityEvidenceInstallationToken();
            }

            Func<bool> telemetryEnabled = () => configuration.CommunityTelemetryEnabled;
            if (capabilities.CommunityEvidenceEndpoint is { } evidenceEndpoint)
            {
                communityEvidenceCollector = new CommunityEvidenceCollector(
                    pluginInterface.GetPluginConfigDirectory(),
                    installationToken
                        ?? throw new InvalidOperationException(
                            "Installation token is required for community evidence upload."),
                    evidenceEndpoint,
                    pluginLog,
                    httpMessageHandler: DetailedMapHostOptions.CreatePinnedHttpMessageHandler(capabilities.ServerCertificateSha256),
                    isEnabled: telemetryEnabled);
            }
            if (capabilities.UsageTelemetryEndpoint is { } telemetryEndpoint)
            {
                usageTelemetryCollector = new CommunityUsageTelemetryCollector(
                    pluginInterface.GetPluginConfigDirectory(),
                    installationToken
                        ?? throw new InvalidOperationException(
                            "Installation token is required for usage telemetry."),
                    hostVersion,
                    telemetryEndpoint,
                    pluginLog,
                    httpMessageHandler: DetailedMapHostOptions.CreatePinnedHttpMessageHandler(capabilities.ServerCertificateSha256),
                    isEnabled: telemetryEnabled);
            }
            if (capabilities.LongRunLogEndpoint is { } longRunLogEndpoint)
            {
                longRunLogCollector = new CommunityLongRunLogCollector(
                    pluginInterface.GetPluginConfigDirectory(),
                    installationToken
                        ?? throw new InvalidOperationException(
                            "Installation token is required for long-run log upload."),
                    hostVersion,
                    longRunLogEndpoint,
                    pluginLog,
                    httpMessageHandler: DetailedMapHostOptions.CreatePinnedHttpMessageHandler(capabilities.ServerCertificateSha256),
                    isEnabled: telemetryEnabled);
            }

            _communityEvidenceCollector = communityEvidenceCollector;
            _usageTelemetryCollector = usageTelemetryCollector;
            _longRunLogCollector = longRunLogCollector;

            IRunTelemetryObserver? runTelemetryObserver =
                usageTelemetryCollector != null && longRunLogCollector != null
                    ? new CompositeRunTelemetryObserver(
                        usageTelemetryCollector,
                        longRunLogCollector)
                    : usageTelemetryCollector ?? (IRunTelemetryObserver?)longRunLogCollector;

            var mapOptions = NewFolder3BuildProfile.CreateDetailedMapHostOptions(telemetryEnabled);

            // FsdApplication injects the shared Dalamud services required by FSD.
            var yAxisController = new YAxisAdjustController(configuration, objectTable, partyList, pluginLog);
            yAxis = yAxisController;
            _yAxis = yAxisController;
            potdSpeed = new DeepDungeonSpeedController(
                framework,
                conditions,
                objectTable,
                interop,
                sigScanner,
                pluginLog,
                dungeonId => configuration.GetSpeedProfile(dungeonId).Enabled,
                dungeonId => configuration.GetSpeedProfile(dungeonId).SpeedAddition,
                dungeonId => configuration.GetSpeedProfile(dungeonId).MaxAcceleration);
            _potdSpeed = potdSpeed;
            movement = new DeepDungeonMovementController(conditions, objectTable, interop, pluginLog, configuration);
            _movement = movement;
            potdActionBlocker = new PotdMachinistActionBlocker(
                commandManager, gameData, clientState, conditions, objectTable, interop, pluginLog);
            _potdActionBlocker = potdActionBlocker;
            application = FsdApplication.CreateStandalone(
                pluginInterface,
                configuration,
                ProductIdentity.HostIdentity,
                hostVersion,
                mapOptions,
                playerYOffsetProvider: () => yAxisController.ActualYOffset,
                floorEvidenceObserver: _communityEvidenceCollector,
                runTelemetryObserver: runTelemetryObserver,
                tryAuthorizeFsdStart: _accessGate.TryAuthorizeFsdStart,
                fsdStartDenialNoticeProvider: () => _accessGate.FsdStartDenialNotice,
                movementSpeedProvider: _potdSpeed.GetNavigationMovementSpeed,
                knockbackPreventedProvider: () => _movement.IsKnockbackPrevented);
            _application = application;

            combatRecovery = new CombatRecovery(clientState, conditions, objectTable, targets, gameData, interop);
            _combatRecovery = combatRecovery;
            machinistRotation = new DeepDungeonMachinistRotation(
                configuration, clientState, conditions, objectTable, targets, jobGauges, gameData, commandManager, pluginLog);
            _machinistRotation = machinistRotation;
            blackMageRotation = new DeepDungeonBlackMageRotation(
                configuration, clientState, conditions, objectTable, targets, jobGauges, gameData, commandManager, pluginLog);
            _blackMageRotation = blackMageRotation;
            autoFood = new AutoFoodController(
                configuration, clientState, conditions, objectTable, gameData, pluginLog);
            _autoFood = autoFood;
            reconnect = new ReconnectController(_application, clientState, playerState, objectTable,
                conditions, gameGui, gameData, pluginLog);
            _reconnect = reconnect;
            pixelFonts = new PixelFonts(pluginInterface, pluginLog);
            _pixelFonts = pixelFonts;
            pixelTheme = new PixelTheme(textureProvider, pluginLog);
            _pixelTheme = pixelTheme;
            _window = new FsdWindow(_application, _yAxis, _machinistRotation, _blackMageRotation, _autoFood, _reconnect,
                configuration, _potdSpeed, _movement, _pixelFonts, _pixelTheme, hostVersion, SwitchToCompactMode);
            _compactWindow = new FsdCompactWindow(_application, _autoFood, _reconnect, configuration, _pixelFonts, _pixelTheme, SwitchToFullMode);
            _windows.AddWindow(_window);
            _windows.AddWindow(_compactWindow);

            _commandManager.AddHandler(ProductIdentity.Command, new CommandInfo(OnCommand)
            {
                HelpMessage = $"Open {ProductIdentity.DisplayName} Deep Dungeon FSD."
            });
            commandRegistered = true;

            _pluginInterface.UiBuilder.Draw += Draw;
            drawSubscribed = true;
            _pluginInterface.UiBuilder.OpenConfigUi += OpenWindow;
            configSubscribed = true;
            _framework.Update += OnFrameworkUpdate;
            frameworkSubscribed = true;

            if (savedConfiguration == null)
                configuration.Save(configuration.Fsd);
        }
        catch (Exception startupError)
        {
            var rollbackErrors = new List<Exception>();
            RollBack(() => { if (frameworkSubscribed) _framework.Update -= OnFrameworkUpdate; }, rollbackErrors);
            RollBack(() => { if (configSubscribed) _pluginInterface.UiBuilder.OpenConfigUi -= OpenWindow; }, rollbackErrors);
            RollBack(() => { if (drawSubscribed) _pluginInterface.UiBuilder.Draw -= Draw; }, rollbackErrors);
            RollBack(() => { if (commandRegistered) _commandManager.RemoveHandler(ProductIdentity.Command); }, rollbackErrors);
            RollBack(_windows.RemoveAllWindows, rollbackErrors);
            RollBack(() => pixelTheme?.Dispose(), rollbackErrors);
            RollBack(() => pixelFonts?.Dispose(), rollbackErrors);
            RollBack(() => reconnect?.Dispose(), rollbackErrors);
            RollBack(() => autoFood?.Dispose(), rollbackErrors);
            RollBack(() => blackMageRotation?.Dispose(), rollbackErrors);
            RollBack(() => machinistRotation?.Dispose(), rollbackErrors);
            RollBack(() => combatRecovery?.Dispose(), rollbackErrors);
            RollBack(() => application?.Dispose(), rollbackErrors);
            RollBack(() => potdActionBlocker?.Dispose(), rollbackErrors);
            RollBack(() => movement?.Dispose(), rollbackErrors);
            RollBack(() => potdSpeed?.Dispose(), rollbackErrors);
            RollBack(() => yAxis?.Dispose(), rollbackErrors);
            RollBack(() => communityEvidenceCollector?.Dispose(), rollbackErrors);
            RollBack(() => usageTelemetryCollector?.Dispose(), rollbackErrors);
            RollBack(() => longRunLogCollector?.Dispose(), rollbackErrors);
            RollBack(() => { if (nativeInteropInitialized) ExpansionInterop.Uninit(); }, rollbackErrors);
            RollBack(() => { if (omenInitialized) DService.Uninit(); }, rollbackErrors);

            if (rollbackErrors.Count == 0)
                throw;

            rollbackErrors.Insert(0, startupError);
            throw new AggregateException("Standalone FSD startup and rollback both failed.", rollbackErrors);
        }
    }

    private static void DeleteLegacyRejectedUploads(string configDirectory, IPluginLog log)
    {
        foreach (string spool in new[] { "DetailedMapEvidence", "UsageTelemetry", "LongRunLogs" })
        {
            string directory = Path.Combine(configDirectory, spool, "rejected");
            if (!Directory.Exists(directory))
                continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    try { File.Delete(file); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    { log.Warning(error, "Rejected upload could not be deleted: {FileName}", Path.GetFileName(file)); }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { log.Warning(error, "Rejected upload directory could not be cleaned: {Spool}", spool); }
        }
    }

    private static void RollBack(Action action, List<Exception> errors)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
    }

    private void Draw()
    {
        _windows.Draw();
        _yAxis.DrawOverlay();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        bool connected = _reconnect.Update();
        if (connected)
            _application.Update(framework);
        _movement.Update(connected ? _application.CurrentDeepDungeonState : default);
        bool scathe = _application.UpdateRetreatScathe(connected && _potdActionBlocker.CanReserveSpells);
        bool builtInRotationActive =
            _machinistRotation.ShouldSuppressExternalRsr(_application.IsRunActive, connected) ||
            _blackMageRotation.ShouldSuppressExternalAcr(_application.IsRunActive, connected);
        _potdActionBlocker.Update(_application.IsRunActive, connected, scathe, builtInRotationActive);
        var dutyState = connected ? _application.CurrentDeepDungeonState : default;
        _yAxis.Update(dutyState);
        bool isBossFloor = dutyState.IsValid && dutyState.FloorKind == DeepDungeon.Fsd.Runtime.DeepDungeonFloorKind.Boss;
        _autoFood.Update(connected, _application.IsRunActive, dutyState.IsInDuty || dutyState.IsInDeepDungeonTerritory, isBossFloor);
        bool yAxisOffsetActive = MathF.Abs(_yAxis.ActualYOffset) > 0.0001f && !GroundPullHeight.Suspended;
        _machinistRotation.Update(_application.IsRunActive, _application.CanRecoverCombat && !scathe,
            _application.CanStartBossCombat, connected, dutyState, yAxisOffsetActive);
        _blackMageRotation.Update(_application.IsRunActive, _application.CanRecoverCombat && !scathe,
            _application.CanStartBossCombat, connected, dutyState, yAxisOffsetActive);
        _combatRecovery.Update(_application.IsRunActive, _application.CanRecoverCombat && !scathe,
            _application.CanStartBossCombat, connected, _application.CurrentDeepDungeonState);
        if (connected)
        {
            var cfg = _configuration.Fsd;
            var farming = cfg.Farming;
            string? scenario = farming.DungeonId switch
            {
                3 when farming.OrthosHoard && !farming.RelicMaterial && !farming.FreeExploration &&
                    farming.GetPreferences(cfg, FarmingMode.Hoard).BandedEnabled == true =>
                    DetailedMapScenarioCatalog.EurekaOrthos21To30.Key,
                4 => CommunityUsageTelemetryScenarios.MapScenarioIndex(cfg.NecromancerFsdScenarioIndex),
                _ => null
            };
            bool detailed = _configuration.CommunityTelemetryEnabled && cfg.UseDetailedMap && scenario != null && _application.ActiveDetailedMapReleaseId != null;
            bool captureEvidence = _configuration.CommunityTelemetryEnabled;
            _communityEvidenceCollector?.ObserveRunState(
                _application.IsRunActive, captureEvidence, _application.ActiveDetailedMapReleaseId);
            _usageTelemetryCollector?.ObserveRunState(_application.IsRunActive, detailed, scenario);
        }
    }

    private void OnCommand(string command, string arguments)
    {
        var args = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (args.Length > 0 && args[0].Equals("fsd", StringComparison.OrdinalIgnoreCase))
            _application.HandleCommand(args[1..]);
        else
            ToggleActiveWindow();
    }

    private void ToggleActiveWindow()
    {
        if (_window.IsOpen || _compactWindow.IsOpen)
        {
            _window.IsOpen = false;
            _compactWindow.IsOpen = false;
            return;
        }
        OpenWindow();
    }

    private void OpenWindow()
    {
        if (_configuration.CompactUiMode)
        {
            _window.IsOpen = false;
            _compactWindow.IsOpen = true;
        }
        else
        {
            _compactWindow.IsOpen = false;
            _window.IsOpen = true;
        }
    }

    private void SwitchToCompactMode()
    {
        _configuration.CompactUiMode = true;
        _configuration.SavePluginConfig();
        _window.IsOpen = false;
        _compactWindow.IsOpen = true;
    }

    private void SwitchToFullMode()
    {
        _configuration.CompactUiMode = false;
        _configuration.SavePluginConfig();
        _compactWindow.IsOpen = false;
        _window.IsOpen = true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _framework.Update -= OnFrameworkUpdate;
        _pluginInterface.UiBuilder.OpenConfigUi -= OpenWindow;
        _pluginInterface.UiBuilder.Draw -= Draw;
        _commandManager.RemoveHandler(ProductIdentity.Command);
        _windows.RemoveAllWindows();
        _pixelTheme.Dispose();
        _pixelFonts.Dispose();
        _reconnect.Dispose();
        _autoFood.Dispose();
        _blackMageRotation.Dispose();
        _machinistRotation.Dispose();
        _combatRecovery.Dispose();
        _potdActionBlocker.Dispose();
        try { _application.Dispose(); }
        finally
        {
            _movement.Dispose();
            _potdSpeed.Dispose();
            _yAxis.Dispose();
        }
        _communityEvidenceCollector?.Dispose();
        _usageTelemetryCollector?.Dispose();
        _longRunLogCollector?.Dispose();
        ExpansionInterop.Uninit();
        DService.Uninit();
        _disposed = true;
    }
}
