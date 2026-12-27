using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace ArtOfRallyMultiplayer
{
    /// <summary>Controlador principal del mod (persistente entre escenas).</summary>
    public sealed partial class Mp : MonoBehaviour
    {
        internal static Mp I;

        internal const int MainMenuScene = 3;
        const float SnapInterval = 0.05f;   // 20 Hz
        const float GoDelay = 1.5f;         // margen antes de la cuenta atrás

        // ---- carrera
        internal RacePlan Plan;             // carrera en curso / preparándose
        internal bool RaceActive;           // estamos en (o cargando) el tramo de Plan
        internal Phase LocalPhase = Phase.Menu;
        internal int LocalFinishMs = -1;
        internal float LocalProgress;
        internal bool HostSettingUp;        // el anfitrión está en el menú de contrarreloj
        internal bool GuestHostChoosing;    // (invitado) el anfitrión está eligiendo tramo
        int setupRaceId;
        int racedRaceId;
        bool pendingApply;                  // (invitado) aplicar Plan en cuanto sea posible
        bool guestShowConditions;           // (invitado) abrir la pantalla de condiciones en cuanto se pueda
        bool reopenRoom;                    // de vuelta de una carrera: abrir la sala en el menú
        internal bool GoReceived;
        internal float GoAt;
        bool goSent;
        readonly HashSet<ulong> goSentTo = new HashSet<ulong>();
        float nextSnap;
        internal string Notice;             // aviso temporal
        float noticeUntil;

        internal readonly StageTrack Track = new StageTrack();

        static readonly AccessTools.FieldRef<EventManager> eventManagerRef =
            AccessTools.StaticFieldRefAccess<EventManager>(AccessTools.Field(typeof(GameEntryPoint), "eventManager"));

        /// <summary>El EventManager si ya existe (sin crearlo, a diferencia de GameEntryPoint.EventManager).</summary>
        internal static EventManager ExistingEventManager()
        {
            try { return eventManagerRef(); } catch { return null; }
        }

        void Awake()
        {
            I = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void Start()
        {
            InitSteam();
            StartUpdateCheck();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try { LeaveLobby(); } catch { }
        }

        void OnApplicationQuit()
        {
            try { LeaveLobby(); } catch { }
        }

        internal void ShowNotice(string text, float seconds = 6f)
        {
            Notice = text;
            noticeUntil = Time.realtimeSinceStartup + seconds;
        }

        internal string CurrentNotice => Time.realtimeSinceStartup < noticeUntil ? Notice : null;

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (!SteamReady && Time.frameCount % 120 == 0) InitSteam();
            try { TickNetwork(now); }
            catch (Exception e) { Plugin.Log.LogError("Network: " + e); }

            try { TickMenu(now); }
            catch (Exception e) { LogOnce("Menu: " + e); }

            try { TickGarage(now); }
            catch (Exception e) { LogOnce("Garage: " + e); }

            try { TickStage(now); }
            catch (Exception e) { LogOnce("Stage: " + e); }

            try { TickGrid(now); }
            catch (Exception e) { LogOnce("Grid: " + e); }

            try { TickPause(now); }
            catch (Exception e) { LogOnce("Pause: " + e); }

            try { TickLiveRace(now); }
            catch (Exception e) { LogOnce("Live race: " + e); }

            try { TickRaceEnd(now); }
            catch (Exception e) { LogOnce("Race close: " + e); }

            try { TickRally(now); }
            catch (Exception e) { LogOnce("Rally: " + e); }

            try { TickResults(now); }
            catch (Exception e) { LogOnce("Results: " + e); }

            try { TickParked(); }
            catch (Exception e) { LogOnce("Parked car: " + e); }

            try { TickSpectator(now); }
            catch (Exception e) { LogOnce("Spectator: " + e); }

            try { TickBots(now); }
            catch (Exception e) { LogOnce("Test drivers: " + e); }
        }

        string lastLogged;
        void LogOnce(string msg)
        {
            if (msg == lastLogged) return;
            lastLogged = msg;
            Plugin.Log.LogError(msg);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.buildIndex != MainMenuScene)
            {
                // Rally: del tramo anterior al siguiente sin pasar por el menú.
                if (RaceActive) ResetStageObjects();
                return;
            }
            if (Plan?.Rally != null) { CapturePodium(); RestoreSingleStage(); }
            // De vuelta al menú principal: la carrera ha terminado.
            reopenRoom = RaceActive && InRoom;
            foreach (var p in Peers.Values) { p.Car?.Destroy(); p.Car = null; p.Buffer.Clear(); }
            if (RaceActive && Plan != null && Plan.RaceId == racedRaceId) Plan = null;
            RaceActive = false;
            HostSettingUp = false;
            LocalPhase = Phase.Menu;
            LocalFinishMs = -1;
            GoReceived = false;
            goSent = false;
            goSentTo.Clear();
            gridShownAt = -1f;
            Track.Clear();
            ResetMenuRefs();
            if (Plan != null && !IsHost) pendingApply = true; // llegó un plan nuevo durante la carrera
            SendStateNow();
        }

        /// <summary>Lo que pertenecía a la escena del tramo anterior (coches de los demás, recorrido, parrilla).</summary>
        void ResetStageObjects()
        {
            foreach (var p in Peers.Values) { p.Car?.Destroy(); p.Car = null; p.Buffer.Clear(); }
            Track.Clear();
            gridShownAt = -1f;
        }

        /// <summary>
        /// De vuelta de un rally, la contrarreloj vuelve a tener un solo tramo (el primero), para que
        /// la de un jugador no cargue uno de los del rally ni muestre sus estampas.
        /// </summary>
        static void RestoreSingleStage()
        {
            try
            {
                var rd = GameModeManager.GetRallyDataCurrentGameMode();
                if (rd?.StageList == null) return;
                var first = rd.StageList.Count > 0 ? rd.StageList[0] : null;
                rd.SetStageCount(1);
                if (first != null) rd.SetStage(0, first);
                rd.CurrentStageIndex = 0;
            }
            catch (Exception e) { Plugin.Log.LogWarning("Rally: could not restore the time attack stage: " + e.Message); }
        }

        void OnEnteredRoom()
        {
            Plan = null;
            GuestHostChoosing = false;
        }

        void OnLeftRoom()
        {
            if (!RaceActive) Plan = null;
            HostSettingUp = false;
            GuestHostChoosing = false;
            pendingApply = false;
            guestShowConditions = false;
        }

        // ------------------------------------------------------ coche local

        internal static (string prefab, Livery livery) LocalCar()
        {
            try
            {
                if (GameModeManager.GameMode != GameModeManager.GAME_MODES.TIME_ATTACK) return (null, null);
                var car = GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar;
                return car == null ? (null, null) : (car.prefabName, car.livery);
            }
            catch { return (null, null); }
        }

        // ------------------------------------------------------ anfitrión

        /// <summary>El anfitrión pulsa "empezar carrera": abre la pantalla de condiciones.</summary>
        internal void HostBeginSetup()
        {
            if (!IsHost) return;
            if (Members().Count < 2) { Error = "Necesitas al menos 2 pilotos en la sala."; return; }
            setupRaceId = UnityEngine.Random.Range(1, int.MaxValue);
            Plan = null;
            HostSettingUp = true;
            LocalPhase = Phase.Setup;
            lastMode = GameModeKind.Quick;
            Broadcast(Packet.Build(Msg.Setup, w => { w.Write(setupRaceId); w.Write((byte)GameModeKind.Quick); }), true);
            var c = Conditions.Clone();
            NormalizeConditions(c);
            SetConditions(c);
            SendStateNow();
            ShowConditionsScreen();
        }

        /// <summary>Construye el plan con la selección actual del menú de contrarreloj.</summary>
        RacePlan BuildPlanFromSelection()
        {
            var rd = GameModeManager.GetRallyDataCurrentGameMode();
            if (rd == null || rd.StageList == null || rd.StageList.Count == 0) return null;
            if (rd.CurrentArea == AreaManager.Areas.CUSTOM)
            {
                ShowNotice("Los tramos de mods (custom) no están soportados en multijugador.", 8f);
                return null;
            }
            var st = rd.StageList[0];
            var p = new RacePlan
            {
                RaceId = setupRaceId != 0 ? setupRaceId : UnityEngine.Random.Range(1, int.MaxValue),
                Area = (int)rd.CurrentArea,
                Scene = st.SceneConstant,
                Forward = st.IsForwardStage,
                StageName = st.Name ?? "",
                Weather = (int)st.Weather,
                CarClass = (int)GameModeManager.GetSeasonDataCurrentGameMode().CarClass,
                Collisions = Collisions,
                Grid = ShuffledGrid(),
            };
            // Lo que salió del sorteo de condiciones sigue siendo secreto.
            if (Plan != null && Plan.RaceId == p.RaceId) p.Secret = Plan.Secret;
            return p;
        }

        /// <summary>Pilotos de la sala en orden de parrilla aleatorio.</summary>
        List<ulong> ShuffledGrid()
        {
            var grid = new List<ulong>();
            foreach (var m in Members()) grid.Add(m.m_SteamID);
            for (int i = grid.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (grid[i], grid[j]) = (grid[j], grid[i]);
            }
            return grid;
        }

        /// <summary>El anfitrión ha confirmado tramo/clima/categoría en el menú de contrarreloj.</summary>
        internal void OnHostStageConfirmed()
        {
            if (!IsHost) return;
            if (!HostSettingUp)
            {
                // Tras una carrera el anfitrión vuelve directamente a la contrarreloj: otra carrera.
                if (Members().Count < 2) return;
                setupRaceId = UnityEngine.Random.Range(1, int.MaxValue);
                HostSettingUp = true;
                Broadcast(Packet.Build(Msg.Setup, w => { w.Write(setupRaceId); w.Write((byte)GameModeKind.Quick); }), true);
            }
            var p = BuildPlanFromSelection();
            if (p == null) return;
            // Conserva el orden de parrilla si ya se había sorteado
            if (Plan != null && Plan.RaceId == p.RaceId && Plan.Grid.Count == p.Grid.Count) p.Grid = Plan.Grid;
            // El plan ya enviado desde la pantalla de condiciones: no hace falta repetirlo.
            if (p.SameRace(Plan)) { LocalPhase = Phase.Garage; SendStateNow(); return; }
            Plan = p;
            LocalPhase = Phase.Garage;
            Broadcast(Packet.Build(Msg.Plan, Plan.Write), true);
            SendStateNow();
            Plugin.Log.LogInfo($"Plan sent: area {p.Area}, stage '{p.StageName}' ({(p.Forward ? "forward" : "reverse")}), weather {p.Weather}, class {p.CarClass}, {p.Grid.Count} drivers.");
        }

        /// <summary>Estamos en el tramo de una carrera multijugador.</summary>
        internal bool InMpStage => RaceActive && Plan != null && InRoom && !InMainMenuScene;

        /// <summary>RallyManager.LoadFirstStage: se va a cargar el tramo.</summary>
        internal void OnLoadFirstStage()
        {
            if (!InRoom || GameModeManager.GameMode != GameModeManager.GAME_MODES.TIME_ATTACK) return;
            if (IsHost && Plan?.Rally != null)
            {
                // Rally: el plan del tramo ya está decidido (los tramos se sortearon al empezar).
                Broadcast(Packet.Build(Msg.Plan, Plan.Write), true);
            }
            else if (IsHost)
            {
                if (!HostSettingUp && Plan == null) return; // contrarreloj en solitario
                var fresh = BuildPlanFromSelection();
                if (fresh == null) { HostSettingUp = false; return; }
                if (Plan != null && Plan.RaceId == fresh.RaceId) fresh.Grid = Plan.Grid;
                Plan = fresh;
                Broadcast(Packet.Build(Msg.Plan, Plan.Write), true);
            }
            else
            {
                if (Plan == null) return;
                EnforcePlan(Plan);
            }
            HostSettingUp = false;
            pendingApply = false;
            RaceActive = true;
            racedRaceId = Plan.RaceId;
            if (Plan.Rally == null || Plan.Rally.Index == 0) ResetCarCondition();
            LocalPhase = Phase.Loading;
            LocalFinishMs = -1;
            GoReceived = false;
            goSent = false;
            goSentTo.Clear();
            nextStageAt = -1f;
            gridShownAt = -1f; // la del tramo anterior daría la salida antes de llegar a la parrilla
            allArrivedAt = -1f;
            ResetRaceEnd();
            SendStateNow();
            Plugin.Log.LogInfo("Loading multiplayer stage " + Plan.RaceId);
        }

        // ------------------------------------------------------ invitado

        void OnHostSetup(int raceId, GameModeKind mode)
        {
            GuestHostChoosing = true;
            guestSetupMode = mode;
            guestShowConditions = true;
            // Si vuelves antes de que se cierre, los demás siguen corriendo: en la sala verás cómo va.
            if (RaceOver) ShowNotice("El anfitrión está eligiendo el tramo…", 5f);
        }

        void OnPlan(RacePlan p)
        {
            // Un tramo de un rally del que has quedado fuera (lo sigues desde la sala).
            if (p.Rally != null && !p.Grid.Contains(Me.m_SteamID)) return;
            bool isNew = Plan == null || Plan.RaceId != p.RaceId;
            // El mismo plan repetido (p. ej. al cargar el anfitrión): no hay que volver al garaje.
            if (!isNew && p.SameRace(Plan)) { Plan.Grid = p.Grid; return; }
            Plan = p;
            GuestHostChoosing = false;
            if (RaceActive && racedRaceId == p.RaceId) return; // ya estamos en esta carrera
            if (isNew) { GoReceived = false; LocalFinishMs = -1; }
            if (!RaceActive)
            {
                pendingApply = true;
                ShowNotice("¡Tramo elegido! Elige tu coche.", 5f);
            }
            else ShowNotice("El anfitrión ha preparado otra carrera. Vuelve al menú para unirte.", 8f);
            SendStateNow();
        }

        void OnCancel(int raceId)
        {
            guestShowConditions = false;
            if (Plan != null && Plan.RaceId == raceId && !RaceActive)
            {
                Plan = null;
                pendingApply = false;
                ShowNotice("El anfitrión ha cancelado la carrera.");
            }
            GuestHostChoosing = false;
        }

        void OnGo(int raceId, float delay, float rttToHost)
        {
            if (Plan == null || raceId != Plan.RaceId || !RaceActive) return;
            if (GoReceived) return;
            GoReceived = true;
            GoAt = Time.realtimeSinceStartup + Mathf.Max(0f, delay - rttToHost * 0.5f);
        }

        /// <summary>Índices del menú de contrarreloj para un plan (dependen de los DLC instalados).</summary>
        internal static bool ResolveIndexes(RacePlan p, out int stageIdx, out int weatherIdx, out string problem)
        {
            stageIdx = weatherIdx = 0;
            problem = null;
            var area = (AreaManager.Areas)p.Area;
            var stages = AreaManager.GetStagesForCurrentArea(area);
            if (stages == null) { problem = "No tienes disponible ese país (¿falta un DLC?)."; return false; }
            stageIdx = -1;
            for (int i = 0; i < stages.Count; i++)
                if (stages[i].SceneConstant == p.Scene && stages[i].IsForwardStage == p.Forward) { stageIdx = i; break; }
            if (stageIdx < 0)
                for (int i = 0; i < stages.Count; i++)
                    if (stages[i].Name == p.StageName) { stageIdx = i; break; }
            if (stageIdx < 0) { problem = "No tienes el tramo '" + p.StageName + "' (¿falta un DLC?)."; return false; }
            var weathers = AreaManager.GetWeatherForCurrentArea(area);
            weatherIdx = Math.Max(0, weathers.IndexOf((ConditionTypes.Weather)p.Weather));
            return true;
        }

        /// <summary>Fuerza la selección del plan en los datos de la contrarreloj.</summary>
        static void EnforcePlan(RacePlan p)
        {
            if (!ResolveIndexes(p, out int stageIdx, out int weatherIdx, out string problem))
            {
                Plugin.Log.LogWarning(problem);
                return;
            }
            if (p.Rally != null) { EnforceRally(p); return; }
            var rd = GameModeManager.GetRallyDataCurrentGameMode();
            var area = (AreaManager.Areas)p.Area;
            // Un solo tramo (tras un rally quedarían los suyos).
            if (rd.StageList == null || rd.StageList.Count != 1) rd.SetStageCount(1);
            rd.CurrentStageIndex = 0;
            rd.SetArea(p.Area);
            int idx = stageIdx;
            rd.SetStage(CustomButtonEvents_TimeChaser.FIRST_STAGE_INDEX, AreaManager.GetStageByIndex(ref idx, area));
            rd.SetWeatherForStage(CustomButtonEvents_TimeChaser.FIRST_STAGE_INDEX, AreaManager.GetWeatherForCurrentArea(area, weatherIdx));
            var season = GameModeManager.GetSeasonDataCurrentGameMode();
            var st = rd.StageList[0];
            st.LeaderboardString = LeaderboardStringBuilder.BuildLeaderboardString(st.Area, st.LeaderboardStagePrefixString,
                st.IsForwardStage, st.Weather, season.SelectedCar, season.CarClass);
            TimeChaserSettings.SaveIndexes(p.Area, stageIdx, weatherIdx, (int)season.CarClass);
        }

        // ------------------------------------------------------ en el tramo

        void TickStage(float now)
        {
            if (!RaceActive || Plan == null) return;
            var em = ExistingEventManager() as StageSceneManager;
            var pm = em?.playerManager;
            if (pm == null || pm.PlayerObject == null) return;

            UpdateLocalPhase(em);
            // El progreso se mide desde el punto de salida (igual para todos, estén en la casilla que estén).
            if (!Track.Ready) Track.Build(Grid.Spawn(Plan.Forward)?.position ?? pm.PlayerObject.transform.position, Plan.Forward);
            LocalProgress = Track.Update(pm.PlayerObject.transform.position);
            if (LocalPhase == Phase.Finished) LocalProgress = 1f;

            if (InRoom && now >= nextSnap && LocalPhase >= Phase.Loading)
            {
                nextSnap = now + SnapInterval;
                var body = pm.playerRigidBody;
                var t = pm.PlayerObject.transform;
                var snap = new Snapshot
                {
                    Time = now,
                    Position = t.position,
                    Rotation = t.rotation,
                    Velocity = body ? body.velocity : Vector3.zero,
                    Progress = LocalProgress,
                    WheelSpeed = body ? Vector3.Dot(body.velocity, t.forward) / 0.32f : 0f,
                    Steer = pm.carcontroller ? Mathf.Clamp(pm.carcontroller.steerInput, -1f, 1f) : 0f,
                    Flags = pm.carcontroller && pm.carcontroller.brakeKey ? Snapshot.FlagBrake : (byte)0,
                };
                var data = Packet.Build(Msg.Snap, w => { w.Write(Plan.RaceId); w.Write((byte)LocalPhase); snap.Write(w); });
                Broadcast(data, false);
            }

            if (IsHost) HostCheckGo(now);
            UpdateRemoteCars(now);
        }

        void UpdateLocalPhase(StageSceneManager em)
        {
            if (LocalPhase == Phase.Finished || LocalPhase == Phase.Dnf) return;
            Phase before = LocalPhase;
            switch (em.status)
            {
                // En la introducción aún no se está en la parrilla (cuenta como llegando).
                case EventStatusEnums.EventStatus.IN_PRE_STAGE_SCREEN:
                    if (LocalPhase < Phase.PreStage || LocalPhase == Phase.Racing) LocalPhase = Phase.PreStage;
                    break;
                case EventStatusEnums.EventStatus.WAITING_TO_BEGIN:
                    if (LocalPhase < Phase.Ready) LocalPhase = Phase.Ready;
                    break;
                case EventStatusEnums.EventStatus.UNDERWAY:
                case EventStatusEnums.EventStatus.PAUSED:
                    LocalPhase = Phase.Racing;
                    break;
            }
            if (before != LocalPhase) SendStateNow();
        }

        /// <summary>El jugador local ha pulsado "empezar" en la pantalla previa.</summary>
        internal void MarkLocalReady()
        {
            if (LocalPhase < Phase.Ready) LocalPhase = Phase.Ready;
            SendStateNow();
        }

        /// <summary>Pilotos de la parrilla que siguen en la sala (incluido el local).</summary>
        internal List<CSteamID> Participants()
        {
            var list = new List<CSteamID>();
            if (Plan == null) return list;
            var me = Me;
            foreach (ulong id in Plan.Grid)
            {
                if (id == me.m_SteamID) list.Add(me);
                else if (Peers.ContainsKey(id)) list.Add(new CSteamID(id));
            }
            return list;
        }

        internal Phase PhaseOf(CSteamID id)
        {
            if (id == Me) return LocalPhase;
            return Peers.TryGetValue(id.m_SteamID, out var p) ? p.Phase : Phase.Menu;
        }

        /// <summary>¿Va a correr este piloto? (está en la sala y trabajando en esta carrera)</summary>
        internal bool IsComing(CSteamID id)
        {
            if (id == Me) return true;
            if (!Peers.TryGetValue(id.m_SteamID, out var p)) return false;
            return p.RaceId == Plan?.RaceId && p.Phase >= Phase.Garage;
        }

        void HostCheckGo(float now)
        {
            if (!goSent)
            {
                if (HostGridDue(now)) ForceGo();
                return;
            }
            // Pilotos que llegan tarde: salen en cuanto llegan a la parrilla.
            foreach (var p in Peers.Values)
            {
                if (goSentTo.Contains(p.Id.m_SteamID)) continue;
                if (p.RaceId == Plan.RaceId && p.Phase >= Phase.PreStage)
                {
                    goSentTo.Add(p.Id.m_SteamID);
                    Send(p.Id, Packet.Build(Msg.Go, w => { w.Write(Plan.RaceId); w.Write(0f); }), true);
                }
            }
        }

        /// <summary>El anfitrión da la salida a los que están en la parrilla.</summary>
        void ForceGo()
        {
            if (!IsHost || Plan == null || goSent) return;
            goSent = true;
            foreach (var p in Peers.Values)
            {
                if (p.RaceId != Plan.RaceId || p.Phase < Phase.PreStage) continue;
                goSentTo.Add(p.Id.m_SteamID);
                Send(p.Id, Packet.Build(Msg.Go, w => { w.Write(Plan.RaceId); w.Write(GoDelay); }), true);
            }
            GoReceived = true;
            GoAt = Time.realtimeSinceStartup + GoDelay;
            Plugin.Log.LogInfo("Start given.");
        }

        /// <summary>Fin del tramo (meta o daño terminal).</summary>
        internal void OnLocalFinished(bool terminalDamage)
        {
            if (!RaceActive || Plan == null) return;
            if (LocalPhase == Phase.Finished || LocalPhase == Phase.Dnf) return;
            int ms = -1;
            try { ms = GameEntryPoint.EventManager.stageTimerManager.GetStageTimeMSInt(); } catch { }
            LocalPhase = terminalDamage ? Phase.Dnf : Phase.Finished;
            LocalFinishMs = terminalDamage ? -1 : ms;
            LocalProgress = terminalDamage ? LocalProgress : 1f;
            Broadcast(Packet.Build(Msg.Finish, w => { w.Write(Plan.RaceId); w.Write(ms); w.Write(terminalDamage); }), true);
            SendStateNow();
        }

        /// <summary>Clasificación: llegados por tiempo, luego en carrera por progreso, luego abandonos.</summary>
        internal List<(CSteamID id, string name, Phase phase, float progress, int ms)> Standings()
        {
            var list = new List<(CSteamID, string, Phase, float, int)>();
            foreach (var id in Participants())
            {
                if (!IsComing(id)) continue;
                if (id == Me) list.Add((id, NameOf(id), LocalPhase, LocalProgress, LocalFinishMs));
                else
                {
                    var p = Peers[id.m_SteamID];
                    list.Add((id, p.Name, p.Phase, p.Phase == Phase.Finished ? 1f : p.Progress, p.FinishMs));
                }
            }
            int Rank(Phase ph) => ph == Phase.Finished ? 0 : ph == Phase.Dnf ? 2 : 1;
            list.Sort((a, b) =>
            {
                int ra = Rank(a.Item3), rb = Rank(b.Item3);
                if (ra != rb) return ra.CompareTo(rb);
                if (ra == 0) return a.Item5.CompareTo(b.Item5);
                return b.Item4.CompareTo(a.Item4);
            });
            return list;
        }

        // ------------------------------------------------------ parrilla

        /// <summary>Casilla de parrilla del jugador local: punto del suelo y orientación.</summary>
        internal bool MyGridPose(out Vector3 ground, out Quaternion rot)
        {
            ground = Vector3.zero; rot = Quaternion.identity;
            if (!RaceActive || Plan == null) return false;
            int slot = Plan.SlotOf(Me.m_SteamID);
            if (slot < 0) return false;
            return Grid.Pose(slot, Plan.Grid.Count, Plan.Forward, null, out ground, out rot);
        }
    }

    /// <summary>
    /// Parrilla de salida: 2 columnas intercaladas a lo largo de la carretera, desde el punto de
    /// salida del juego hacia atrás (la pole, en el propio punto de salida, antes de la puerta).
    /// Todos la calculan igual a partir de datos del tramo, sin depender de dónde esté cada coche.
    /// </summary>
    internal static class Grid
    {
        const float Lateral = 1.4f;    // distancia de cada columna a la línea central (m)
        const float RowGap = 6.5f;     // distancia entre filas (m); la columna derecha va media fila atrás

        /// <summary>Metros por detrás del punto de salida de una casilla.</summary>
        public static float Back(int slot) => (slot / 2) * RowGap + (slot % 2) * (RowGap * 0.5f);

        /// <summary>Distancia entre la primera y la última casilla (m).</summary>
        public static float Length(int count) => count <= 1 ? 0f : Back(count - 1);

        internal static Transform Spawn(bool forward) =>
            GameObject.Find(forward ? "SpawnPositionForward" : "SpawnPositionReverse")?.transform;

        /// <summary>¿Está en la zona de parrilla? (detrás del punto de salida, sin alejarse de ella)</summary>
        public static bool InGridZone(Vector3 pos, bool forward)
        {
            var spawn = Spawn(forward);
            if (!spawn) return false;
            Vector3 d = pos - spawn.position;
            Vector3 fwd = Flat(spawn.forward, Vector3.forward);
            float along = Vector3.Dot(d, fwd);
            float side = Vector3.Dot(d, Vector3.Cross(Vector3.up, fwd));
            return along < 0.5f && along > -(Length(6) + 8f) && Mathf.Abs(side) < 8f;
        }

        /// <summary>
        /// Punto del suelo y orientación de una casilla. Sigue la línea central de la carretera
        /// (los waypoints del juego) y, si no la hay, la orientación del punto de salida.
        /// </summary>
        public static bool Pose(int slot, int count, bool forward, Transform ignore, out Vector3 ground, out Quaternion rot)
        {
            ground = Vector3.zero; rot = Quaternion.identity;
            var spawn = Spawn(forward);
            if (!spawn) return false;
            Vector3 s = spawn.position;
            Vector3 spawnFwd = Flat(spawn.forward, Vector3.forward);
            float back = Back(slot);
            float side = count <= 1 ? 0f : (slot % 2 == 0 ? -Lateral : Lateral);

            Vector3 centre, tangent;
            float y0;
            var path = new StageTrack();
            path.Build(s, forward);
            if (path.HasPath)
            {
                float d0 = path.DistanceAt(s);
                CentreAt(path, d0, out Vector3 c0, out _);
                CentreAt(path, d0 - back, out centre, out tangent);
                y0 = c0.y;
            }
            else
            {
                centre = s - spawnFwd * back;
                tangent = spawnFwd;
                y0 = s.y;
            }
            Vector3 right = Vector3.Cross(Vector3.up, tangent);
            Vector3 at = centre + right * side;

            // Altura: la del suelo, buscando cerca de la altura esperada (el suelo de la salida más la
            // pendiente de la carretera) para no acabar encima de un árbol o de la pancarta.
            float gs = GroundY(s, s.y - 1f, ignore);
            float expected = (float.IsNaN(gs) ? s.y - 1f : gs) + (centre.y - y0);
            float g = GroundY(at, expected, ignore);
            at.y = float.IsNaN(g) ? expected : g;
            ground = at;
            rot = Quaternion.LookRotation(tangent, Vector3.up);
            return true;
        }

        /// <summary>Punto de la línea central y su dirección (suavizada); antes del inicio, en recta.</summary>
        static void CentreAt(StageTrack path, float d, out Vector3 centre, out Vector3 tangent)
        {
            if (d < 0f)
            {
                CentreAt(path, 0f, out Vector3 c, out tangent);
                centre = c + tangent * d;
                return;
            }
            path.Sample(d, out centre, out _);
            path.Sample(Mathf.Max(0f, d - 4f), out Vector3 a, out _);
            path.Sample(d + 4f, out Vector3 b, out Vector3 t);
            tangent = Flat(b - a, Flat(t, Vector3.forward));
        }

        static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v = Vector3.ProjectOnPlane(v, Vector3.up);
            return v.sqrMagnitude > 0.0001f ? v.normalized : fallback;
        }

        /// <summary>Coloca el coche local en su casilla, a la altura sobre el suelo que le da el juego.</summary>
        public static void Apply(PlayerManager pm, Vector3 ground, Quaternion rot)
        {
            var car = pm.PlayerObject.transform;
            // El juego acaba de dejar el coche en el punto de salida: su altura sobre el suelo vale para todas.
            float gs = GroundY(car.position, car.position.y - 1f, car);
            float height = float.IsNaN(gs) ? 0.6f : Mathf.Clamp(car.position.y - gs, 0f, 2f);
            Vector3 target = ground + Vector3.up * height;
            car.SetPositionAndRotation(target, rot);
            if (pm.playerRigidBody)
            {
                pm.playerRigidBody.position = target;
                pm.playerRigidBody.rotation = rot;
                pm.playerRigidBody.velocity = Vector3.zero;
                pm.playerRigidBody.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>Altura del terreno (el impacto más cercano a la altura esperada), sin contar coches.</summary>
        public static float GroundY(Vector3 at, float expectedY, Transform ignore)
        {
            var hits = Physics.RaycastAll(new Vector3(at.x, expectedY + 4f, at.z), Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN, bestErr = float.MaxValue;
            foreach (var h in hits)
            {
                if (ignore && h.collider.transform.IsChildOf(ignore)) continue;
                if (h.collider.GetComponentInParent<RemoteCarTag>() != null) continue;
                if (h.collider.attachedRigidbody && !h.collider.attachedRigidbody.isKinematic) continue; // otros coches
                float err = Mathf.Abs(h.point.y - expectedY);
                if (err < bestErr) { bestErr = err; best = h.point.y; }
            }
            return best;
        }
    }
}
