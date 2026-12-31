using SPTushonka.Reflection.Il2Cpp;
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Matchmaker;
using HarmonyLib;

namespace CLASSIFIED
{
    /// <summary>
    /// Prefixes on the start of each load step. All the async ones are patched on the method that
    /// returns the Task, which runs synchronously up to its first await, so the prefix fires the
    /// moment the step begins.
    ///
    /// DebugTimeMeasurer.StartWithToken would name every step for free, but it is a one-line
    /// static the JIT can inline, so a patch on it is not guaranteed to run.
    /// </summary>
    internal static class Patches
    {
        internal static void Apply()
        {
            MethodInfo splashAwake = AccessTools.Method(typeof(SplashScreenPanel), nameof(SplashScreenPanel.Awake));
            if (splashAwake != null)
            {
                new SplashAwakePatch(splashAwake).Enable();
            }
            else
            {
                ClassifiedPlugin.Logger.LogWarning("SplashScreenPanel.Awake not found; the game's splash will show before the terminal.");
            }

            Prefix(AccessTools.Method(typeof(TarkovApplication).BaseType, nameof(TarkovApplication.RunFilesChecking)), nameof(VerifyFiles), t => new VerifyFilesPatch(t).Enable());
            Prefix(AccessTools.Method(typeof(ClientApplicationInitOperation), nameof(ClientApplicationInitOperation.Execute)), nameof(MountBundles), t => new MountBundlesPatch(t).Enable());
            Prefix(AccessTools.Method(typeof(UiPools), nameof(UiPools.Init)), nameof(BuildInterface), t => new BuildInterfacePatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LoadLoginScenes)), nameof(LoginScenes), t => new LoginScenesPatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.CreateBackend)), nameof(Connect), t => new ConnectPatch(t).Enable());
            // The steps of 1.3.5's own launch, in the order its log shows them. The items are read
            // while the character selection loads, and again, with the rest of the game's data, once
            // a character is picked.
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LoadCharacterSelectionExpansionsSettings)), nameof(ItemDatabase), t => new ItemDatabasePatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.PrepareGame)), nameof(GameData), t => new GameDataPatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication.GlobalsDataLoader), nameof(TarkovApplication.GlobalsDataLoader.Apply)), nameof(GameSettings), t => new GameSettingsPatch(t).Enable());
            // SelectProfile is inlined in 1.3.5; CompleteSelectedProfile finishes the same job.
            Prefix(AccessTools.Method(typeof(DataPrepareOperation), nameof(DataPrepareOperation.CompleteSelectedProfile)), nameof(SelectProfile), t => new SelectProfilePatch(t).Enable());
            Prefix(AccessTools.Method(typeof(PlayerVoiceLoader), nameof(PlayerVoiceLoader.LoadVoice)), nameof(Voice), t => new VoicePatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.StartMenuSecondBatchNetworkLoad)), nameof(MenuData), t => new MenuDataPatch(t).Enable());
            Prefix(AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.MainMenu)), nameof(MainMenu), t => new MainMenuPatch(t).Enable());

            // The overlay draws over everything, so any error the game raises during loading
            // takes it down at once rather than sitting hidden behind it.
            foreach (MethodInfo method in typeof(PreloaderUI).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (method.Name == nameof(PreloaderUI.ShowErrorScreen) || method.Name == nameof(PreloaderUI.ShowCriticalErrorScreen))
                {
                    new ErrorShownPatch(method).Enable();
                }
            }

            // ACCESS GRANTED carries the same fix; once is enough.
            if (!ClassifiedPlugin.AccessGrantedInstalled)
            {
                MenuBackgroundFix.Apply();
            }
            ApplyDeploy();

            // After the after-action report (or a raid that ended without one) the game unloads
            // the raid and loads the menu again; the launch's own steps from the item database on
            // mark the rest of the way.
            MethodInfo comeback = AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.ComebackToMainMenu));
            if (comeback != null)
            {
                new ComingBackPatch(comeback).Enable();
            }
            else
            {
                ClassifiedPlugin.Logger.LogWarning("TarkovApplication.ComebackToMainMenu not found; the terminal will not show after raids.");
            }

            MethodInfo show = AccessTools.Method(typeof(ProfileLoadingScreen), nameof(ProfileLoadingScreen.Show), new[] { typeof(bool) });
            if (show == null)
            {
                ClassifiedPlugin.Logger.LogError("ProfileLoadingScreen.Show(bool) not found; the readout will not appear.");
                return;
            }
            new ScreenShownPatch(show).Enable();
        }

        private static void Prefix(MethodInfo target, string prefix, Action<MethodInfo> enable)
        {
            if (target == null)
            {
                // A missing step is only a gap in the list, not a reason to lose the rest.
                ClassifiedPlugin.Logger.LogWarning($"No method found for step '{prefix}'; it will show as skipped.");
                return;
            }
            enable(target);
        }

        private static void ScreenShown(ProfileLoadingScreen __instance, bool loading)
        {
            if (!loading || !ClassifiedPlugin.Showing)
            {
                return;
            }
            // On a launch the run is already going from the splash; this only picks up the screen.
            StartupTracker.BeginRun(StepId.Connect);
            Overlay.Begin(__instance);
        }

        /// <summary>
        /// The game's splash is the first thing it draws. Take over from it: hide it and start the
        /// terminal, so a launch is one unbroken sequence. Also called from the plugin's Awake in
        /// case the splash woke before the plugin loaded.
        /// </summary>
        internal static void SplashAwake(SplashScreenPanel __instance)
        {
            if (!ClassifiedPlugin.Showing || __instance == null)
            {
                return;
            }
            if (__instance._canvas != null)
            {
                __instance._canvas.enabled = false;
            }
            StartupTracker.BeginRun(StepId.VerifyFiles);
            Overlay.BeginBoot(__instance);
        }

        private static void VerifyFiles() => StartupTracker.Reach(StepId.VerifyFiles);
        private static void MountBundles() => StartupTracker.Reach(StepId.MountBundles);
        private static void BuildInterface() => StartupTracker.Reach(StepId.BuildInterface);
        private static void LoginScenes() => StartupTracker.Reach(StepId.LoginScenes);
        private static void Connect() => StartupTracker.Reach(StepId.Connect);

        private static void ErrorShown() => Overlay.HideNow();

        private static void ItemDatabase() => StartupTracker.Reach(StepId.ItemDatabase);

        private static void GameData()
        {
            NoteItemCount();
            StartupTracker.Reach(StepId.GameData);
        }

        private static void GameSettings()
        {
            NoteItemCount();
            StartupTracker.Reach(StepId.GameSettings);
        }

        private static void SelectProfile(IEftSession backendSession)
        {
            StartupTracker.Reach(StepId.SelectProfile);
            try
            {
                Profile profile = backendSession?.Profile;
                if (profile?.Info != null)
                {
                    StartupTracker.SetDetail(StepId.SelectProfile, $"{profile.Info.Nickname}, level {profile.Info.Level}");
                    StartupTracker.NoteProfile(profile.Info.Nickname,
                        profile.Info.Side == EPlayerSide.Bear ? "BEAR" : profile.Info.Side == EPlayerSide.Usec ? "USEC" : null,
                        profile.Info.Level);
                    StartupTracker.NoteQuests(ActiveQuests(profile));
                    // The terminal may be wearing last launch's faction, or none: put it right.
                    Overlay.ProfileKnown();
                }
            }
            catch (Exception e)
            {
                ClassifiedPlugin.Logger.LogDebug($"No profile detail: {e.Message}");
            }
        }

        /// <summary>The names of the profile's tasks under way, in the game's language; none it cannot name.</summary>
        private static List<string> ActiveQuests(Profile profile)
        {
            var names = new List<string>();
            if (profile.QuestsData == null)
            {
                return names;
            }
            foreach (EFT.Quests.QuestStatusData quest in profile.QuestsData)
            {
                if (quest == null || string.IsNullOrEmpty(quest.Id)
                    || (quest.Status != EFT.Quests.EQuestStatus.Started && quest.Status != EFT.Quests.EQuestStatus.AvailableForFinish))
                {
                    continue;
                }
                string key = quest.Id + " name";
                string name;
                try
                {
                    name = key.Localized();
                }
                catch (Exception)
                {
                    continue;
                }
                // An unloaded locale hands the key back.
                if (string.IsNullOrEmpty(name) || name == key || name.EndsWith(" name") || name.Length > 60)
                {
                    continue;
                }
                names.Add(name.Trim());
                if (names.Count >= 12)
                {
                    break;
                }
            }
            ClassifiedPlugin.Logger.LogInfo($"Profile: {names.Count} tasks under way known to the terminal.");
            return names;
        }

        /// <summary>
        /// The raid load: the deploy screen showing (the run starts in a prefix, since the screen
        /// sends its first status from inside Show), its statuses, whether it can be cancelled, the
        /// final countdown, and the raid starting. Each hook stands alone: a missing one is logged
        /// and the rest still work.
        /// </summary>
        private static void ApplyDeploy()
        {
            MethodInfo show = null;
            foreach (MethodInfo method in typeof(MatchmakerTimeHasCome).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                // SPT 5 / EFT 1.3.5: Show(controller); the raid settings travel on the controller.
                if (method.Name == nameof(MatchmakerTimeHasCome.Show) && method.GetParameters().Length == 1)
                {
                    show = method;
                }
            }
            if (show == null)
            {
                ClassifiedPlugin.Logger.LogWarning("MatchmakerTimeHasCome.Show not found; the terminal will not show while raids load.");
                return;
            }
            new DeployShownPatch(show).Enable();
            DeployScene.Apply();
            DeployHook(AccessTools.Method(typeof(MatchingProgressView), nameof(MatchingProgressView.UpdateStatus)), nameof(DeployStatus), t => new DeployStatusPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(MatchmakerTimeHasCome), nameof(MatchmakerTimeHasCome.ChangeCancelButtonVisibility)), nameof(CancelAvailable), t => new CancelAvailablePatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(MatchmakerFinalCountdown), nameof(MatchmakerFinalCountdown.Show), new[] { typeof(MatchmakerFinalCountdown.FinalCountdownScreenController) }), nameof(CountdownShown), t => new CountdownShownPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted)), nameof(RaidStarted), t => new RaidStartedPatch(t).Enable());

            // Every cutscene played in a raid goes through this, before its first frame.
            DeployHook(AccessTools.Method(typeof(CommonAssets.Scripts.Cutscenes.CutscenesClientController), nameof(CommonAssets.Scripts.Cutscenes.CutscenesClientController.StartShowTimeline)), nameof(CutsceneStarting), t => new CutsceneStartingPatch(t).Enable());

            // Inside "Starting the raid", which the deploy screen is told nothing about: the points
            // the game itself passes, in this order. A game that skips one just shows fewer steps.
            DeployHook(AccessTools.Method(typeof(EFT.Utilities.ClientMetricsEvents), nameof(EFT.Utilities.ClientMetricsEvents.SetPlayerSpawnEvent)), nameof(OperatorSpawning), t => new OperatorSpawningPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(EFT.CameraControl.PlayerCameraController), nameof(EFT.CameraControl.PlayerCameraController.Create)), nameof(OperatorPlaced), t => new OperatorPlacedPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(EFT.Utilities.ClientMetricsEvents), nameof(EFT.Utilities.ClientMetricsEvents.SetGamePooled)), nameof(LootReady), t => new LootReadyPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(InGameMemoryManagement), nameof(InGameMemoryManagement.EnterRaidMemoryMode)), nameof(LastChecks), t => new LastChecksPatch(t).Enable());
            // SPT 5 / EFT 1.3.5 has two weather controllers; a map uses one of them.
            DeployHook(AccessTools.Method(typeof(EFT.Weather.WeatherControllerMono), nameof(EFT.Weather.WeatherControllerMono.SetWeatherNodes)), nameof(WeatherSet), t => new WeatherSetMonoPatch(t).Enable());
            DeployHook(AccessTools.Method(typeof(EFT.Weather.WeatherControllerRs), nameof(EFT.Weather.WeatherControllerRs.SetWeatherNodes)), nameof(WeatherSet), t => new WeatherSetRsPatch(t).Enable());
        }

        private static void DeployHook(MethodInfo target, string hook, Action<MethodInfo> enable)
        {
            if (target == null)
            {
                ClassifiedPlugin.Logger.LogWarning($"No method found for raid-load hook '{hook}'; the raid-loading terminal works without it.");
                return;
            }
            enable(target);
        }

        private static void DeployShown(MatchmakerTimeHasCome __instance, MatchmakerTimeHasCome.TimeHasComeScreenController controller)
        {
            RaidSettings raidSettings = controller?.RaidSettings;
            try
            {
                if (!ClassifiedPlugin.ShowThisDeploy())
                {
                    // A transit goes from the raid's unloading straight to the next raid's load,
                    // never reaching the main menu the after-raid terminal waits for.
                    Overlay.StepAsideForRaid("the game went straight on to load a raid (a transit)");
                    return;
                }
                StartupTracker.BeginDeploy(raidSettings?.SelectedLocation?.Id);
                RaidBrief.Read(raidSettings, controller?.Session);
                Overlay.BeginDeploy(__instance, raidSettings);
            }
            catch (Exception e)
            {
                // Never let the terminal stand between the player and a raid.
                ClassifiedPlugin.Logger.LogError("Raid-loading terminal failed to start: " + e);
                Overlay.HideNow();
            }
        }

        private static void ComingBack()
        {
            try
            {
                if (ClassifiedPlugin.ShowThisReturn() && StartupTracker.BeginReturn())
                {
                    Overlay.BeginReturn();
                }
            }
            catch (Exception e)
            {
                // Never let the terminal stand between the player and the menu.
                ClassifiedPlugin.Logger.LogError("After-raid terminal failed to start: " + e);
                Overlay.HideNow();
            }
        }

        private static void DeployStatus(MatchingProgressView __instance)
        {
            MatchingProgress progress = __instance._matchingProgress;
            if (progress == null)
            {
                return;
            }
            Il2CppSystem.Nullable<float> stageProgress = progress.CurrentStageProgress;
            StartupTracker.DeployStage(progress.CurrentStage, stageProgress.HasValue ? stageProgress.Value : (float?)null);
        }

        private static void CancelAvailable(bool available) => Overlay.CanCancel = available;

        private static void CountdownShown(MatchmakerFinalCountdown __instance, MatchmakerFinalCountdown.FinalCountdownScreenController controller)
        {
            DeployScene.CountdownShown(__instance);
            if (controller == null)
            {
                return;
            }
            float seconds = (float)(controller.GameStartTime.ToManaged() - EFT.DateTimeExtensions.Now.ToManaged()).TotalSeconds;
            StartupTracker.ReachCountdown(seconds);
            Overlay.Countdown(seconds);
        }

        private static void OperatorSpawning() => StartupTracker.ReachDeploy(StepId.DeployOperator);

        /// <summary>The operator is in and has a camera: the loot is next.</summary>
        private static void OperatorPlaced() => StartupTracker.ReachDeploy(StepId.DeployLoot);

        private static void LootReady() => StartupTracker.ReachDeploy(StepId.DeployHostiles);

        /// <summary>The game tidies its memory once, right before the countdown.</summary>
        private static void LastChecks() => StartupTracker.ReachDeploy(StepId.DeployFinal);

        private static void WeatherSet(EFT.Weather.IWeatherCurve sky) => RaidBrief.NoteWeather(sky);

        private static void RaidStarted()
        {
            Overlay.RaidStarted();
            // Whatever else is still up, the raid is live: it must never play behind the terminal.
            Overlay.StepAsideForRaid("the raid started");
        }

        private static void CutsceneStarting() => Overlay.CutsceneStarted("a cutscene is starting in the raid");

        private static void Voice() => StartupTracker.Reach(StepId.Voice);

        /// <summary>
        /// On a launch the tasks and traders come after the voice. On the way back from a raid the
        /// game fetches them before it, and that is most of the wait.
        /// </summary>
        private static void MenuData()
        {
            if (StartupTracker.Kind != RunKind.Launch || StartupTracker.Current >= (int)StepId.Voice)
            {
                StartupTracker.Reach(StepId.MenuData);
            }
        }

        private static void MainMenu() => StartupTracker.Reach(StepId.MainMenu);

        private static int _itemCount;

        /// <summary>
        /// Puts the item count on the item database step. Also polled by the overlay while the
        /// step runs, so the number climbs if the game fills the table as it goes; the text is
        /// only rebuilt when the count moves.
        /// </summary>
        internal static void NoteItemCount()
        {
            if (Singleton<ItemFactory>.Instantiated && Singleton<ItemFactory>.Instance.ItemTemplates != null)
            {
                int count = Singleton<ItemFactory>.Instance.ItemTemplates.Count;
                if (count != _itemCount || StartupTracker.Detail((int)StepId.ItemDatabase) == null)
                {
                    _itemCount = count;
                    StartupTracker.SetDetail(StepId.ItemDatabase, $"{count:N0} items");
                }
            }
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class VerifyFilesPatch : ClassifiedTargetPatch
        {
            internal VerifyFilesPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => VerifyFiles();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class MountBundlesPatch : ClassifiedTargetPatch
        {
            internal MountBundlesPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => MountBundles();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class BuildInterfacePatch : ClassifiedTargetPatch
        {
            internal BuildInterfacePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => BuildInterface();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class LoginScenesPatch : ClassifiedTargetPatch
        {
            internal LoginScenesPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => LoginScenes();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class ConnectPatch : ClassifiedTargetPatch
        {
            internal ConnectPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => Connect();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class ItemDatabasePatch : ClassifiedTargetPatch
        {
            internal ItemDatabasePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => ItemDatabase();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class GameSettingsPatch : ClassifiedTargetPatch
        {
            internal GameSettingsPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => GameSettings();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class SelectProfilePatch : ClassifiedTargetPatch
        {
            internal SelectProfilePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix(IEftSession backendSession) => SelectProfile(backendSession);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class MenuDataPatch : ClassifiedTargetPatch
        {
            internal MenuDataPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => MenuData();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class VoicePatch : ClassifiedTargetPatch
        {
            internal VoicePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => Voice();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class MainMenuPatch : ClassifiedTargetPatch
        {
            internal MainMenuPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => MainMenu();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class SplashAwakePatch : ClassifiedTargetPatch
        {
            internal SplashAwakePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(SplashScreenPanel __instance) => SplashAwake(__instance);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class ErrorShownPatch : ClassifiedTargetPatch
        {
            internal ErrorShownPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix() => ErrorShown();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class ComingBackPatch : ClassifiedTargetPatch
        {
            internal ComingBackPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => ComingBack();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class ScreenShownPatch : ClassifiedTargetPatch
        {
            internal ScreenShownPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(ProfileLoadingScreen __instance, bool loading) => ScreenShown(__instance, loading);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class DeployShownPatch : ClassifiedTargetPatch
        {
            internal DeployShownPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix(MatchmakerTimeHasCome __instance, MatchmakerTimeHasCome.TimeHasComeScreenController controller) => DeployShown(__instance, controller);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class DeployStatusPatch : ClassifiedTargetPatch
        {
            internal DeployStatusPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(MatchingProgressView __instance) => DeployStatus(__instance);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class CancelAvailablePatch : ClassifiedTargetPatch
        {
            internal CancelAvailablePatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(bool available) => CancelAvailable(available);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class CountdownShownPatch : ClassifiedTargetPatch
        {
            internal CountdownShownPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(MatchmakerFinalCountdown __instance, MatchmakerFinalCountdown.FinalCountdownScreenController controller) => CountdownShown(__instance, controller);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class RaidStartedPatch : ClassifiedTargetPatch
        {
            internal RaidStartedPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix() => RaidStarted();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class CutsceneStartingPatch : ClassifiedTargetPatch
        {
            internal CutsceneStartingPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => CutsceneStarting();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class GameDataPatch : ClassifiedTargetPatch
        {
            internal GameDataPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => GameData();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class OperatorSpawningPatch : ClassifiedTargetPatch
        {
            internal OperatorSpawningPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => OperatorSpawning();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class OperatorPlacedPatch : ClassifiedTargetPatch
        {
            internal OperatorPlacedPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix() => OperatorPlaced();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class LootReadyPatch : ClassifiedTargetPatch
        {
            internal LootReadyPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => LootReady();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class LastChecksPatch : ClassifiedTargetPatch
        {
            internal LastChecksPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPrefix]
            private static void Prefix() => LastChecks();
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class WeatherSetMonoPatch : ClassifiedTargetPatch
        {
            internal WeatherSetMonoPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(EFT.Weather.WeatherControllerMono __instance) => WeatherSet(__instance.backendWeatherCurve);
        }

        /// <summary>SPT 5: ModulePatch, one instance per target; forwards to the method that always did this.</summary>
        private sealed class WeatherSetRsPatch : ClassifiedTargetPatch
        {
            internal WeatherSetRsPatch(System.Reflection.MethodBase target) : base(target)
            {
            }

            [SPTushonka.Reflection.Patching.PatchPostfix]
            private static void Postfix(EFT.Weather.WeatherControllerRs __instance) => WeatherSet(__instance._backendWeatherCurve);
        }
    }
}
