using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Rally por etapas: varios tramos seguidos del mismo país, con clasificación por tiempo
    /// acumulado. Cada tramo es una carrera normal (parrilla, salida, resultados); al cerrarse, el
    /// anfitrión apunta los tiempos y, pasados unos segundos, todos cargan el siguiente desde el
    /// propio tramo, sin volver al menú ni al garaje.
    ///
    /// Quien abandona un tramo (por voluntad propia o por daño terminal) queda fuera del rally y
    /// vuelve a la sala, donde lo sigue en directo. Quien sigue corriendo cuando se cierra el tramo
    /// (fuera de tiempo) continúa, con el tiempo hasta el cierre más un minuto. El rally termina en el último tramo, cuando quedan
    /// menos de 2 pilotos o si queda fuera el anfitrión (es quien lo lleva).
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>Segundos con los resultados a la vista antes de cargar el siguiente tramo.</summary>
        const float RallyGap = 5f;
        /// <summary>Lo más que se espera, desde el cierre, a que todos vean los resultados.</summary>
        const float ResultsWaitMax = 15f;
        float closedAt = -1f;               // (anfitrión) cierre del tramo, esperando a los resultados
        readonly HashSet<ulong> resultsSeen = new HashSet<ulong>(); // (anfitrión) ya ven los resultados
        int resultsSeenFor;                 // carrera a la que se refiere resultsSeen

        /// <summary>Modo de la última partida preparada: «otra» vuelve a sus opciones.</summary>
        internal enum GameModeKind : byte { Quick = 0, Rally = 1 }
        GameModeKind lastMode = GameModeKind.Quick;
        GameModeKind guestSetupMode;        // (invitado) qué está preparando el anfitrión

        /// <summary>Penalización de quien sigue en el tramo cuando se cierra (fuera de tiempo).</summary>
        const int TimeoutPenaltyMs = 60000;
        readonly HashSet<ulong> timedOut = new HashSet<ulong>(); // (anfitrión) fuera de tiempo en el último cierre

        float nextStageAt = -1f;            // cuándo se carga el siguiente tramo (-1 = no toca)
        int rallyClosedFor;                 // (anfitrión) carrera cuyo tramo ya se ha apuntado

        internal RallyInfo Rally => Plan?.Rally;
        internal bool InRally => Rally != null;

        /// <summary>Segundos que faltan para el siguiente tramo; -1 si no hay.</summary>
        internal float NextStageCountdown => nextStageAt < 0f ? -1f : Mathf.Max(0f, nextStageAt - Time.realtimeSinceStartup);

        /// <summary>«país · tramo»; en un rally, precedido de «tramo 2 de 4».</summary>
        internal string StageHeading()
        {
            string stage = AreaManager.GetAreaStringLocalized((AreaManager.Areas)Plan.Area) + "  ·  " + Plan.StageName.ToLower();
            return Rally == null ? stage : "tramo " + (Rally.Index + 1) + " de " + Rally.StageCount + "  ·  " + stage;
        }

        /// <summary>¿Ha quedado fuera del rally el piloto local?</summary>
        internal bool OutOfRally => Rally?.Driver(Me.m_SteamID)?.Out ?? false;

        // ------------------------------------------------------ preparar

        /// <summary>Anfitrión: abre las opciones del rally y avisa a los demás, que las ven en directo.</summary>
        internal void HostBeginRallySetup()
        {
            if (!IsHost) return;
            if (Members().Count < 2) { Error = "Necesitas al menos 2 pilotos en la sala."; return; }
            setupRaceId = Random.Range(1, int.MaxValue);
            Plan = null;
            HostSettingUp = true;
            LocalPhase = Phase.Setup;
            lastMode = GameModeKind.Rally;
            Broadcast(Packet.Build(Msg.Setup, w => { w.Write(setupRaceId); w.Write((byte)GameModeKind.Rally); }), true);
            if (rally == null)
                rally = new RallyConditions { Area = Conditions.Area, CarClass = Conditions.CarClass, Collisions = Conditions.Collisions };
            NormalizeRally(rally);
            BroadcastRally();
            SendStateNow();
            ShowRallyScreen();
        }

        void BroadcastRally()
        {
            if (!InRoom || !IsHost || rally == null) return;
            Broadcast(Packet.Build(Msg.RallyConditions, rally.Write), true);
        }

        void OnRallyConditions(RallyConditions c)
        {
            rally = c;
            rallyDirty = true;
        }

        /// <summary>Anfitrión: sortea los tramos del rally y pasa a todos al garaje.</summary>
        internal void HostConfirmRally()
        {
            if (!IsHost || applying || rally == null) return;
            if (Members().Count < 2) { Error = "Necesitas al menos 2 pilotos en la sala."; return; }
            if (!HostSettingUp)
            {
                setupRaceId = Random.Range(1, int.MaxValue);
                HostSettingUp = true;
                Broadcast(Packet.Build(Msg.Setup, w => { w.Write(setupRaceId); w.Write((byte)GameModeKind.Rally); }), true);
            }
            var p = ResolveRally(rally, out string problem);
            if (p == null) { Error = problem; ShowNotice(problem, 8f); return; }
            Plan = p;
            Collisions = p.Collisions;
            LocalPhase = Phase.Garage;
            Broadcast(Packet.Build(Msg.Plan, Plan.Write), true);
            SendStateNow();
            Plugin.Log.LogInfo($"Rally drawn: area {p.Area}, {p.Rally.StageCount} stages, class {p.CarClass}, damage {p.Rally.Damage}, {p.Grid.Count} drivers.");
            ApplyPlan(p);
        }

        /// <summary>Sortea lo que sea aleatorio y construye el plan del primer tramo.</summary>
        RacePlan ResolveRally(RallyConditions c, out string problem)
        {
            problem = null;
            var areas = RaceConditions.AreasIn(CommonAreas());
            if (areas.Count == 0) { problem = "No hay ningún país que tengáis todos."; return null; }
            int area = c.Area == RaceConditions.Random ? areas[Random.Range(0, areas.Count)] : c.Area;
            var scenes = RaceConditions.ScenesOf(area);
            if (scenes.Count == 0) { problem = "No hay tramos en ese país."; return null; }
            var weathers = RaceConditions.WeathersOf(area);

            var info = new RallyInfo { RallyId = Random.Range(1, int.MaxValue), Damage = Mathf.Clamp(c.Damage, 0, 4) };
            // Los tramos aleatorios evitan repetir uno que ya salga en el rally mientras queden otros.
            var used = new HashSet<string>();
            foreach (var s in c.Stages)
                if (!c.StagesForcedRandom && s.Scene != RaceConditions.Random && s.Way != RaceConditions.Direction.Random)
                    used.Add(s.Scene + "/" + (s.Way == RaceConditions.Direction.Forward));
            foreach (var s in c.Stages)
            {
                int scene = c.StagesForcedRandom ? RaceConditions.Random : s.Scene;
                var way = s.Way;
                Stage st = null;
                if (scene == RaceConditions.Random || way == RaceConditions.Direction.Random)
                {
                    var options = new List<Stage>();
                    foreach (var sc in scenes)
                        foreach (bool fwd in new[] { true, false })
                        {
                            if (scene != RaceConditions.Random && sc.SceneConstant != scene) continue;
                            if (way != RaceConditions.Direction.Random && fwd != (way == RaceConditions.Direction.Forward)) continue;
                            var found = RaceConditions.FindStage(area, sc.SceneConstant, fwd);
                            if (found != null) options.Add(found);
                        }
                    var fresh = options.FindAll(o => !used.Contains(o.SceneConstant + "/" + o.IsForwardStage));
                    var pool = fresh.Count > 0 ? fresh : options;
                    if (pool.Count > 0) st = pool[Random.Range(0, pool.Count)];
                }
                else st = RaceConditions.FindStage(area, scene, way == RaceConditions.Direction.Forward);
                if (st == null) { problem = "No se encontró uno de los tramos del rally."; return null; }
                used.Add(st.SceneConstant + "/" + st.IsForwardStage);
                bool randomWeather = c.StagesForcedRandom || s.Weather == RaceConditions.Random || weathers.Count == 0;
                int weather = randomWeather && weathers.Count > 0 ? (int)weathers[Random.Range(0, weathers.Count)] : s.Weather;
                info.Stages.Add(new RallyStageInfo { Scene = st.SceneConstant, Forward = st.IsForwardStage, Name = st.Name ?? "", Weather = weather });
            }

            // Primera salida en orden aleatorio, para que no salga siempre primero el anfitrión.
            var grid = ShuffledGrid();
            foreach (ulong id in grid) info.Drivers.Add(new RallyDriver { Id = id, Name = NameOf(new CSteamID(id)) });
            int carClass = c.CarClass == RaceConditions.Random ? Random.Range(0, RandomClassCount) : c.CarClass;
            return StagePlan(info, setupRaceId != 0 ? setupRaceId : Random.Range(1, int.MaxValue), area, carClass, c.Collisions, grid);
        }

        /// <summary>Plan de la carrera del tramo actual del rally.</summary>
        static RacePlan StagePlan(RallyInfo info, int raceId, int area, int carClass, bool collisions, List<ulong> grid)
        {
            var st = info.Stages[info.Index];
            return new RacePlan
            {
                RaceId = raceId,
                Area = area,
                Scene = st.Scene,
                Forward = st.Forward,
                StageName = st.Name,
                Weather = st.Weather,
                CarClass = carClass,
                Collisions = collisions,
                Grid = grid,
                Rally = info,
            };
        }

        /// <summary>
        /// Deja en los datos de la contrarreloj todos los tramos del rally (así la pantalla de carga
        /// muestra sus estampas) y el actual como el que se va a cargar.
        /// </summary>
        static void EnforceRally(RacePlan p)
        {
            var info = p.Rally;
            var area = (AreaManager.Areas)p.Area;
            var rd = GameModeManager.GetRallyDataCurrentGameMode();
            var season = GameModeManager.GetSeasonDataCurrentGameMode();
            rd.SetStageCount(info.StageCount);
            rd.SetArea(p.Area);
            var stages = AreaManager.GetStagesForCurrentArea(area);
            for (int i = 0; i < info.StageCount; i++)
            {
                var s = info.Stages[i];
                int idx = StageIndexOf(stages, s.Scene, s.Forward, s.Name);
                if (idx < 0) { Plugin.Log.LogWarning("Rally: you don't have the stage '" + s.Name + "'."); continue; }
                // Una copia: el mismo tramo puede salir dos veces con distinto clima.
                var st = new Stage(stages[idx]) { Weather = (ConditionTypes.Weather)s.Weather };
                st.LeaderboardString = LeaderboardStringBuilder.BuildLeaderboardString(st.Area, st.LeaderboardStagePrefixString,
                    st.IsForwardStage, st.Weather, season.SelectedCar, season.CarClass);
                rd.SetStage(i, st);
            }
            rd.CurrentStageIndex = info.Index;
        }

        /// <summary>Índice de un tramo en la lista del país (por escena y sentido, o por nombre); -1 si no está.</summary>
        static int StageIndexOf(List<Stage> stages, int scene, bool forward, string name)
        {
            if (stages == null) return -1;
            for (int i = 0; i < stages.Count; i++)
                if (stages[i].SceneConstant == scene && stages[i].IsForwardStage == forward) return i;
            for (int i = 0; i < stages.Count; i++)
                if (stages[i].Name == name) return i;
            return -1;
        }

        // ------------------------------------------------------ entre tramos

        /// <summary>Anfitrión: al cerrarse un tramo, apunta los tiempos y decide si sigue el rally.</summary>
        void HostCloseRallyStage(float now)
        {
            var info = Rally;
            if (!IsHost || info == null || info.Over || rallyClosedFor == Plan.RaceId) return;
            rallyClosedFor = Plan.RaceId;
            int k = info.Index;
            // Quien se quedó sin terminar al cerrarse el tramo: el tiempo hasta el cierre (todos salen a
            // la vez, así que es el del primero más la ventana de cierre) más la penalización.
            int leaderMs = -1;
            foreach (var id in Participants())
            {
                int t = id == Me ? LocalFinishMs : Peers.TryGetValue(id.m_SteamID, out var pp) ? pp.FinishMs : -1;
                if (PhaseOf(id) == Phase.Finished && t >= 0 && (leaderMs < 0 || t < leaderMs)) leaderMs = t;
            }
            int timedOutMs = leaderMs < 0 ? -1 : leaderMs + Mathf.RoundToInt(FinishWindow * 1000f) + TimeoutPenaltyMs;
            foreach (var d in info.Drivers)
            {
                var id = new CSteamID(d.Id);
                if (string.IsNullOrEmpty(d.Car)) d.Car = CarOf(id) ?? "";
                while (d.Times.Count < k) d.Times.Add(-1);
                if (d.Out) { if (d.Times.Count == k) d.Times.Add(-1); continue; }
                int ms = -1;
                if (Plan.Grid.Contains(d.Id) && IsComing(id) && PhaseOf(id) == Phase.Finished)
                    ms = id == Me ? LocalFinishMs : Peers[d.Id].FinishMs;
                else if (timedOut.Contains(d.Id) && timedOutMs >= 0)
                {
                    ms = timedOutMs;
                    Plugin.Log.LogInfo("Rally: " + d.Name + " out of time, " + ms + " ms with the penalty.");
                }
                if (d.Times.Count == k) d.Times.Add(ms); else d.Times[k] = ms;
                if (ms < 0) { d.Out = true; Plugin.Log.LogInfo("Rally: " + d.Name + " is out."); }
            }
            CheckRallyOver(info);
            Broadcast(Packet.Build(Msg.RallyState, info.Write), true);
            nextStageAt = -1f;
            closedAt = info.Over && !HasPodium(info) ? -1f : now; // al acabar, el podio tras los resultados
            Plugin.Log.LogInfo(info.Over ? "Rally over." : $"Stage {k + 1} closed: waiting for everyone to see the results.");
        }

        /// <summary>
        /// Anfitrión: al cerrarse el tramo por la cuenta atrás, quién seguía corriendo. No han
        /// abandonado (ni por voluntad ni por daños): siguen en el rally con una penalización.
        /// </summary>
        void CollectTimedOut()
        {
            timedOut.Clear();
            foreach (var id in Participants())
                if (IsComing(id) && PhaseOf(id) < Phase.Finished) timedOut.Add(id.m_SteamID);
        }

        /// <summary>El rally termina en el último tramo, con menos de 2 pilotos o sin el anfitrión.</summary>
        void CheckRallyOver(RallyInfo info)
        {
            int active = info.Drivers.FindAll(d => !d.Out).Count;
            bool hostOut = info.Driver(Me.m_SteamID)?.Out ?? true;
            if (info.IsLastStage || active < 2 || hostOut) info.Over = true;
        }

        /// <summary>Tu puesto en un tramo ya cerrado del rally («--» si no lo terminaste); null fuera de un rally.</summary>
        internal string RallyStageRank(int stage)
        {
            var info = Rally;
            if (info == null || !RaceActive) return null;
            int mine = info.Driver(Me.m_SteamID)?.TimeAt(stage) ?? -1;
            if (mine < 0) return "--";
            int rank = 1;
            foreach (var d in info.Drivers)
            {
                int t = d.TimeAt(stage);
                if (t >= 0 && t < mine) rank++;
            }
            return rank.ToString();
        }

        string CarOf(CSteamID id)
        {
            if (id == Me) return GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar?.name?.ToLower();
            return Peers.TryGetValue(id.m_SteamID, out var p) ? CarNameOf(p.CarPrefab) : null;
        }

        void TickRally(float now)
        {
            PublishRallyLock();
            if (IsHost) HostTickResultsWait(now);
            if (!InMpStage || !InRally || nextStageAt < 0f || now < nextStageAt) return;
            nextStageAt = -1f;
            if (Rally.Over) GoToPodium(); // cada uno, a la vez (la cuenta atrás es la misma)
            else if (IsHost) HostNextStage();
        }

        /// <summary>Anfitrión: todos los que siguen en el rally cargan el siguiente tramo.</summary>
        void HostNextStage()
        {
            var info = Rally;
            if (info == null || info.Over) return;
            // Quien ha vuelto a la sala o se ha ido durante la espera, queda fuera.
            foreach (var d in info.Drivers)
            {
                if (d.Out) continue;
                var id = new CSteamID(d.Id);
                if (id == Me) continue;
                if (!Peers.TryGetValue(d.Id, out var p) || p.Phase < Phase.Loading || p.RaceId != Plan.RaceId)
                {
                    d.Out = true;
                    Plugin.Log.LogInfo("Rally: " + d.Name + " left.");
                }
            }
            CheckRallyOver(info);
            if (info.Over)
            {
                Broadcast(Packet.Build(Msg.RallyState, info.Write), true);
                Plugin.Log.LogInfo("Rally over: not enough drivers left.");
                if (HasPodium(info))
                {
                    // Al podio ya: los resultados se han visto durante la espera.
                    int race = Plan.RaceId;
                    Broadcast(Packet.Build(Msg.NextIn, w => { w.Write(race); w.Write(0f); }), true);
                    nextStageAt = Time.realtimeSinceStartup;
                }
                return;
            }
            info.Index++;
            // Salida por la clasificación general: el primero, delante.
            var grid = new List<ulong>();
            foreach (var d in info.General()) if (!d.Out) grid.Add(d.Id);
            Plan = StagePlan(info, Random.Range(1, int.MaxValue), Plan.Area, Plan.CarClass, Plan.Collisions, grid);
            Broadcast(Packet.Build(Msg.Next, Plan.Write), true);
            Plugin.Log.LogInfo($"Rally: stage {info.Index + 1} of {info.StageCount}, '{Plan.StageName}'.");
            LoadRallyStage();
        }

        /// <summary>Al abrirse los resultados en un rally: el anfitrión lo apunta y los invitados se lo dicen.</summary>
        void ReportResultsShown()
        {
            if (!InRally || Plan == null) return;
            if (IsHost) OnResultsShown(Me, Plan.RaceId);
            else Send(Owner, Packet.Build(Msg.ResultsShown, w => w.Write(Plan.RaceId)), true);
        }

        void OnResultsShown(CSteamID id, int raceId)
        {
            if (Plan == null || raceId != Plan.RaceId) return;
            if (resultsSeenFor != raceId) { resultsSeenFor = raceId; resultsSeen.Clear(); }
            resultsSeen.Add(id.m_SteamID);
        }

        /// <summary>
        /// Anfitrión: tras cerrarse el tramo, la cuenta atrás hasta el siguiente empieza cuando todos
        /// los que siguen en el rally ven ya los resultados (el último en llegar tarda: la animación de
        /// meta). Los pilotos de prueba no tienen pantalla: cuentan como vistos.
        /// </summary>
        void HostTickResultsWait(float now)
        {
            var info = Rally;
            if (closedAt < 0f || info == null || (info.Over && !HasPodium(info)) || !InMpStage) return;
            bool all = true;
            foreach (var d in info.Drivers)
            {
                if (d.Out || bots.ContainsKey(d.Id)) continue;
                if (resultsSeenFor != Plan.RaceId || !resultsSeen.Contains(d.Id)) { all = false; break; }
            }
            if (!all && now < closedAt + ResultsWaitMax) return;
            closedAt = -1f;
            nextStageAt = now + RallyGap;
            int race = Plan.RaceId;
            Broadcast(Packet.Build(Msg.NextIn, w => { w.Write(race); w.Write(RallyGap); }), true);
            Plugin.Log.LogInfo(all ? $"Everyone sees the results: next stage in {RallyGap} s."
                : $"Results wait over: next stage in {RallyGap} s.");
        }

        void OnNextIn(int raceId, float seconds, float rttToHost)
        {
            if (Plan?.Rally == null || raceId != Plan.RaceId || (Plan.Rally.Over && !HasPodium(Plan.Rally)) || !InMpStage) return;
            nextStageAt = Time.realtimeSinceStartup + Mathf.Max(0f, seconds - rttToHost * 0.5f);
        }

        void OnRallyState(RallyInfo info)
        {
            if (Plan?.Rally == null || Plan.Rally.RallyId != info.RallyId) return;
            bool wasOut = OutOfRally;
            Plan.Rally = info;
            if (info.Over) nextStageAt = -1f;
            if (!wasOut && OutOfRally && !info.Over) ShowNotice("Has quedado fuera del rally: lo verás desde la sala.", 8f);
        }

        void OnNext(RacePlan p)
        {
            if (p.Rally == null || Plan?.Rally == null || p.Rally.RallyId != Plan.Rally.RallyId || !InMpStage) return;
            nextStageAt = -1f;
            if (!p.Grid.Contains(Me.m_SteamID))
            {
                // Fuera del rally: a la sala, desde donde se sigue la carrera en directo.
                Plan.Rally = p.Rally;
                AbandonAndLeave();
                return;
            }
            Plan = p;
            LoadRallyStage();
        }

        /// <summary>Carga el tramo actual del rally desde el propio tramo anterior.</summary>
        void LoadRallyStage()
        {
            if (Plan?.Rally == null) return;
            if (MpPaused) SetMpPaused(false, null);
            Time.timeScale = 1f;
            try { CarMaterialManager.DisableDirtLock(); } catch { }
            EnforcePlan(Plan);
            GameModeManager.RallyManager.LoadFirstStage();
        }

        /// <summary>Anfitrión: da el rally por terminado (p. ej. al abandonarlo él).</summary>
        /// <summary>Al acabar el rally, todos al menú, donde se abre el podio.</summary>
        void GoToPodium()
        {
            Plugin.Log.LogInfo("Rally over: to the podium.");
            try { CarMaterialManager.DisableDirtLock(); } catch { }
            Time.timeScale = 1f;
            SceneLoader.LoadLevel(MainMenuScene);
        }

        void HostEndRally()
        {
            var info = Rally;
            if (!IsHost || info == null || info.Over) return;
            info.Over = true;
            nextStageAt = -1f;
            Broadcast(Packet.Build(Msg.RallyState, info.Write), true);
            Plugin.Log.LogInfo("Rally ended by the host.");
        }

        bool lobbyLocked;

        /// <summary>
        /// Con un rally en marcha nadie puede entrar en la sala: se suman los tiempos de todos los
        /// tramos, así que llegar tarde no tiene sentido.
        /// </summary>
        void PublishRallyLock()
        {
            bool locked = IsHost && InRally && !Rally.Over;
            if (locked == lobbyLocked || !InRoom) return;
            lobbyLocked = locked;
            SteamMatchmaking.SetLobbyJoinable(Lobby, !locked);
            Plugin.Log.LogInfo(locked ? "Room closed: rally in progress." : "Room open again.");
        }

        /// <summary>Tras un tramo, los pilotos de prueba vuelven a la parrilla del siguiente.</summary>
        static void ResetBotForStage(Peer p, Bot b, int raceId)
        {
            b.RaceId = raceId;
            b.OnGrid = false;
            b.StartedAt = -1f;
            p.Phase = Phase.Loading;
            p.FinishMs = -1;
            p.Progress = 0f;
            p.Buffer.Clear();
        }
    }
}
