using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Parrilla: ocupa el lugar de la pantalla previa del tramo, tras la introducción (o al
    /// saltarla), con la misma cámara del juego. Muestra el tramo y los pilotos en orden de salida;
    /// la salida es automática cuando han llegado todos (tras unos segundos para ver la parrilla)
    /// o, como mucho, a los 30 segundos.
    /// </summary>
    public sealed partial class Mp
    {
        const float GridPreview = 5f;   // segundos viendo la parrilla con todos ya en ella
        const float GridTimeout = 30f;  // como mucho, se sale sin los que no hayan llegado
        const float RepairTime = 30f;   // rally: en los tramos con reparaciones, para hacerlas en la parrilla

        KitScreen gridScreen;
        Text gridHeading, gridSub, gridNote;
        KitButton gridRepairs;
        internal bool Repairing;        // en la pantalla de reparaciones (la ven los demás en la parrilla)
        readonly List<KitRow> gridRows = new List<KitRow>();
        float gridShownAt = -1f;        // cuándo se abrió la parrilla (-1 = aún no)
        float allArrivedAt = -1f;       // (anfitrión) desde cuándo están todos en la parrilla
        bool gridStarted;               // ya se ha lanzado la salida del juego
        float nextGridRefresh;

        internal bool GridScreenOpen => gridScreen && gridScreen.IsTop;

        /// <summary>¿Es la pantalla previa del tramo del juego? (se sustituye por la parrilla)</summary>
        internal static bool IsPreStagePanel(Panel panel)
        {
            var em = ExistingEventManager();
            return em != null && em.preStageScreen && panel && panel.gameObject == em.preStageScreen.gameObject;
        }

        /// <summary>En lugar de la pantalla previa del juego (al acabar o saltar la introducción).</summary>
        internal void ShowGridScreen()
        {
            var pm = UIManager.Instance.PanelManager;
            if (!Kit.Init(pm)) return;
            if (!gridScreen) BuildGridScreen(pm);
            gridScreen.Panel.IsBasePanel = true; // «atrás» no la cierra
            gridStarted = false;
            allArrivedAt = -1f;
            if (gridRepairs) gridRepairs.gameObject.SetActive(false);
            pm.AddPanelClearHistory(gridScreen.Panel);
            gridShownAt = Time.realtimeSinceStartup;
            nextGridRefresh = 0f;
            Plugin.Log.LogInfo("Grid opened.");
        }

        void BuildGridScreen(PanelManager pm)
        {
            var intro = pm.transform.Find("Stage/Intro");
            var s = KitScreen.Create("Multiplayer Grid", "parrilla", intro ? intro : pm.transform);
            var col = s.Column;
            gridHeading = Line(col, Kit.TextKind.Body, "", 1000f, 44f);
            gridSub = Line(col, Kit.TextKind.Info, "", 1000f, 36f);
            KitScreen.Space(col, 24f);
            gridRows.Clear();
            for (int i = 0; i < MaxPlayers; i++)
            {
                var row = KitRow.Create(col, false);
                row.SetWidths(60f, 360f, 300f, 200f, 0f);
                gridRows.Add(row);
            }
            KitScreen.Space(col, 24f);
            gridNote = Line(col, Kit.TextKind.Info, "", 900f, 40f);
            KitScreen.Space(col, 12f);
            gridRepairs = KitButton.Create(col, "reparaciones", OpenRepairs);
            gridRepairs.gameObject.SetActive(false);
            gridScreen = s;
        }

        void TickGrid(float now)
        {
            UpdateRepairing();
            if (!InMpStage || gridShownAt < 0f || gridStarted) return;
            if (GoReceived && LocalPhase < Phase.Finished) { StartFromGrid(); return; }
            if (!gridScreen || !gridScreen.InStack) { RestoreGridCamera(); return; }
            try { TickGridCamera(); }
            catch (System.Exception e) { LogOnce("Grid camera: " + e); }
            if (now < nextGridRefresh) return;
            nextGridRefresh = now + 0.25f;
            RefreshGridScreen();
        }

        void RefreshGridScreen()
        {
            var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
            gridHeading.text = StageHeading();
            var sub = new List<string>();
            if (stage != null)
            {
                try { sub.Add(stage.GetRoadSurfacesString().ToLower()); } catch { }
                try { sub.Add(stage.GetFormattedStageDistance().ToLower()); } catch { }
            }
            sub.Add(Location.GetWeatherString((ConditionTypes.Weather)Plan.Weather).ToLower());
            if (!Plan.Collisions) sub.Add("sin colisiones");
            gridSub.text = string.Join("  ·  ", sub);

            // Pilotos en orden de salida.
            int arrived = 0, total = 0;
            for (int i = 0; i < gridRows.Count; i++)
            {
                var row = gridRows[i];
                if (i >= Plan.Grid.Count) { row.gameObject.SetActive(false); continue; }
                var id = new Steamworks.CSteamID(Plan.Grid[i]);
                bool here = id == Me || Peers.ContainsKey(id.m_SteamID);
                row.gameObject.SetActive(here);
                if (!here) continue;
                var phase = PhaseOf(id);
                string car = id == Me ? GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar?.name?.ToLower()
                    : CarNameOf(Peers[id.m_SteamID].CarPrefab);
                total++;
                if (phase >= Phase.PreStage) arrived++;
                row.Highlight = id == Me;
                bool repairing = id == Me ? Repairing : Peers[id.m_SteamID].Repairing;
                row.Set((i + 1).ToString(), NameOf(id), car ?? "", repairing && phase < Phase.Racing ? "reparando" : GridStateText(phase));
            }

            bool repairs = RepairStage;
            float now = Time.realtimeSinceStartup;
            float left = Mathf.Max(0f, gridShownAt + GridTimeout + (repairs ? RepairTime : 0f) - now);
            float repairLeft = Mathf.Max(0f, gridShownAt + RepairTime - now);
            string wait = arrived < total
                ? "Esperando a los demás pilotos (" + arrived + "/" + total + ")…" + (IsHost ? "  La salida será en " + Mathf.CeilToInt(left) + " s como mucho." : "")
                : "¡Todos en la parrilla! La salida es en unos segundos.";
            gridNote.text = !repairs ? wait
                : repairLeft > 0f ? "Asistencia: tienes unos " + Mathf.CeilToInt(repairLeft) + " s para reparar el coche."
                : arrived < total ? wait : "Fin de la asistencia: la salida es en unos segundos.";

            // Reparaciones: solo si el coche las necesita (como en el juego).
            bool show = repairs && NeedsRepairs() && repairLeft > 0f;
            if (gridRepairs.gameObject.activeSelf != show)
            {
                gridRepairs.gameObject.SetActive(show);
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (show && es) es.SetSelectedGameObject(gridRepairs.gameObject);
            }
        }

        /// <summary>Rally: tramo con asistencia antes de la salida (el 3, el 5…), como en el juego.</summary>
        bool RepairStage => Plan?.Rally != null && Plan.Rally.Damage > 0
            && GameModeManager.GetRallyDataCurrentGameMode() is RallyData rd && rd.DoRepairsOnCurrentStage(Plan.Rally.Index);

        static bool NeedsRepairs()
        {
            try { return GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar.performancePartsCondition.isNeedingRepairs(); }
            catch { return false; }
        }

        /// <summary>¿Estás en la pantalla de reparaciones? (encima de la parrilla, antes de la salida)</summary>
        void UpdateRepairing()
        {
            bool now = InMpStage && !gridStarted && gridShownAt >= 0f && gridScreen && !gridScreen.IsTop && RepairStage
                && Object.FindObjectOfType<RepairsManagerUI>() != null; // solo las activas (no la pausa)
            if (now == Repairing) return;
            Repairing = now;
            SendStateNow();
        }

        /// <summary>La pantalla de reparaciones del juego, la misma que abre su pantalla previa.</summary>
        void OpenRepairs()
        {
            if (!InMpStage || gridStarted || !RepairStage) return;
            try
            {
                GameEntryPoint.EventManager.preStageScreen.RepairsButton.onClick.Invoke();
                Plugin.Log.LogInfo("Repairs opened.");
            }
            catch (System.Exception e) { Plugin.Log.LogError("Repairs: " + e); }
        }

        static string GridStateText(Phase p)
        {
            switch (p)
            {
                case Phase.Menu:
                case Phase.Setup:
                case Phase.Garage: return "cargando";
                case Phase.Loading: return "llegando";
                case Phase.PreStage:
                case Phase.Ready: return "en la parrilla";
                case Phase.Racing: return "en carrera";
                case Phase.Finished: return "en meta";
                case Phase.Dnf: return "abandona";
            }
            return "";
        }

        /// <summary>
        /// Anfitrión: salida unos segundos después de que estén todos en la parrilla (para que el
        /// último también la vea) o al agotarse el tiempo de espera.
        /// </summary>
        bool HostGridDue(float now)
        {
            if (gridShownAt < 0f) return false;
            float extra = RepairStage ? RepairTime : 0f;
            if (now >= gridShownAt + GridTimeout + extra) return true;
            bool all = true;
            foreach (var id in Participants())
                if (IsComing(id) && PhaseOf(id) < Phase.PreStage) { all = false; break; }
            if (!all) { allArrivedAt = -1f; return false; }
            if (allArrivedAt < 0f) allArrivedAt = now;
            return now >= Mathf.Max(allArrivedAt, gridShownAt) + Mathf.Max(GridPreview, extra);
        }

        /// <summary>
        /// Con la orden de salida, lo mismo que «empezar» en la pantalla previa del juego: la espera
        /// de salida con su cuenta atrás, sincronizada por SyncedStartPatch.
        /// </summary>
        void StartFromGrid()
        {
            gridStarted = true;
            RestoreGridCamera(); // la salida y la carrera, con tu coche
            try
            {
                if (gridScreen) gridScreen.Panel.IsBasePanel = false;
                GameEntryPoint.EventManager.preStageScreen.StartStageIgnoreRepairs();
            }
            catch (System.Exception e) { Plugin.Log.LogError("Start from the grid: " + e); }
        }

        /// <summary>Abandona sin salir del tramo.</summary>
        void AbandonAndSpectate()
        {
            if (LocalPhase >= Phase.Finished) return;
            OnLocalFinished(true);
            Plugin.Log.LogInfo("Retired (spectating).");
        }

        /// <summary>Abandona y vuelve a la sala.</summary>
        void AbandonAndLeave()
        {
            if (LocalPhase < Phase.Finished) OnLocalFinished(true);
            if (IsHost && InRally) HostEndRally(); // sin el anfitrión no hay rally
            Plugin.Log.LogInfo("Retired: back to the room.");
            try { CarMaterialManager.DisableDirtLock(); } catch { }
            Time.timeScale = 1f;
            SceneLoader.LoadLevel(MainMenuScene);
        }
    }
}
