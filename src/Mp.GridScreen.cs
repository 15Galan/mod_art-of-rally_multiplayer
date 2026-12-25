using System.Collections;
using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Parrilla: sustituye a la introducción y a la pantalla previa del tramo. Muestra el tramo y
    /// los pilotos en orden de salida mientras cargan; la salida es automática cuando han llegado
    /// todos (tras unos segundos para ver la parrilla) o, como mucho, a los 30 segundos.
    /// </summary>
    public sealed partial class Mp
    {
        const float GridPreview = 5f;   // segundos mínimos viendo la parrilla
        const float GridTimeout = 30f;  // como mucho, se sale sin los que no hayan cargado

        KitScreen gridScreen;
        Text gridHeading, gridSub, gridNote;
        readonly List<KitRow> gridRows = new List<KitRow>();
        KitButton gridSettings, gridSpectate, gridLeave;
        float gridShownAt = -1f;        // cuándo se abrió la parrilla (-1 = aún no)
        bool gridStarted;               // ya se ha lanzado la salida del juego
        float nextGridRefresh;

        internal bool GridScreenOpen => gridScreen && gridScreen.IsTop;

        /// <summary>En lugar de la introducción del juego: la parrilla, en cuanto el coche esté colocado.</summary>
        internal void OnStageIntro(StageIntroCinematic intro)
        {
            gridShownAt = -1f;
            gridStarted = false;
            StartCoroutine(ShowGridWhenPlaced(intro));
        }

        IEnumerator ShowGridWhenPlaced(StageIntroCinematic intro)
        {
            if (intro.Letterbox) intro.Letterbox.alpha = 0f;
            intro.enabled = false;
            // El juego coloca el coche en el primer fotograma de la introducción.
            yield return new WaitForSecondsRealtime(0.5f);
            if (!InMpStage) yield break;
            try { ShowGridScreen(); }
            catch (System.Exception e) { Plugin.Log.LogError("Parrilla: " + e); }
        }

        void ShowGridScreen()
        {
            var pm = UIManager.Instance.PanelManager;
            if (!Kit.Init(pm)) return;
            if (!gridScreen) BuildGridScreen(pm);
            gridScreen.Panel.IsBasePanel = true; // «atrás» no la cierra
            gridScreen.Panel.FirstSelected = gridSettings.gameObject;
            pm.AddPanelClearHistory(gridScreen.Panel);
            pm.SetBackButtonActive(true);  // para volver de los ajustes
            gridShownAt = Time.realtimeSinceStartup;
            nextGridRefresh = 0f;
            Plugin.Log.LogInfo("Parrilla abierta.");
        }

        void BuildGridScreen(PanelManager pm)
        {
            var intro = pm.transform.Find("Stage/Intro");
            var s = KitScreen.Create("Multijugador Parrilla", "parrilla", intro ? intro : pm.transform);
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
            gridSettings = KitButton.Create(col, "ajustes", OpenStageSettings);
            gridSpectate = KitButton.Create(col, "abandonar y espectar", AbandonAndSpectate);
            gridLeave = KitButton.Create(col, "abandonar y salir", AbandonAndLeave);
            gridScreen = s;
        }

        /// <summary>Los ajustes del juego (los mismos que en su pantalla previa); «atrás» vuelve aquí.</summary>
        void OpenStageSettings()
        {
            try { GameEntryPoint.EventManager.preStageScreen.SettingsButton.onClick.Invoke(); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Ajustes: " + e.Message); }
        }

        /// <summary>Abandona sin salir del tramo: se sigue viendo la parrilla y la lista de pilotos.</summary>
        void AbandonAndSpectate()
        {
            if (LocalPhase >= Phase.Finished) return;
            OnLocalFinished(true);
            Plugin.Log.LogInfo("Abandono en la parrilla (espectador).");
            nextGridRefresh = 0f;
        }

        /// <summary>Abandona y vuelve a la sala.</summary>
        void AbandonAndLeave()
        {
            if (LocalPhase < Phase.Finished) OnLocalFinished(true);
            Plugin.Log.LogInfo("Abandono en la parrilla: vuelta a la sala.");
            try { CarMaterialManager.DisableDirtLock(); } catch { }
            Time.timeScale = 1f;
            SceneLoader.LoadLevel(MainMenuScene);
        }

        void TickGrid(float now)
        {
            if (!InMpStage || gridShownAt < 0f || gridStarted) return;
            if (GoReceived && LocalPhase < Phase.Finished) { StartFromGrid(); return; }
            MoveGridCamera(now);
            if (!gridScreen || !gridScreen.InStack || now < nextGridRefresh) return;
            nextGridRefresh = now + 0.25f;
            RefreshGridScreen();
        }

        void RefreshGridScreen()
        {
            var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
            gridHeading.text = AreaManager.GetAreaStringLocalized((AreaManager.Areas)Plan.Area) + " | " + Plan.StageName.ToLower();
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
                row.Set((i + 1).ToString(), NameOf(id), car ?? "", GridStateText(phase));
            }

            bool abandoned = LocalPhase == Phase.Dnf;
            gridSpectate.SetEnabled(!abandoned);
            if (abandoned && UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject == gridSpectate.gameObject)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(gridLeave.gameObject);
            KitScreen.LinkVertical(new Selectable[] { gridSettings, gridSpectate, gridLeave });

            float left = Mathf.Max(0f, gridShownAt + GridTimeout - Time.realtimeSinceStartup);
            gridNote.text = abandoned ? (GoReceived ? "Has abandonado. Los demás ya han salido." : "Has abandonado: verás la salida desde aquí.")
                : arrived < total
                ? "Esperando a que carguen todos (" + arrived + "/" + total + ")…" + (IsHost ? "  La salida será en " + Mathf.CeilToInt(left) + " s como mucho." : "")
                : "¡Todos en la parrilla! La salida es en unos segundos.";
        }

        /// <summary>
        /// Plano abierto de la parrilla, alto y desde delante a un lado, girando despacio. La parrilla
        /// queda a la derecha de la pantalla (a la izquierda está la lista). Durante la «introducción»
        /// el juego no mueve la cámara, así que basta con colocarla en cada fotograma.
        /// </summary>
        void MoveGridCamera(float now)
        {
            var cam = Camera.main;
            var pm = GameEntryPoint.EventManager?.playerManager;
            if (!cam || pm?.PlayerObject == null || !GridOffset(out Vector3 off)) return;
            var rig = cam.transform.parent ? cam.transform.parent : cam.transform;
            var car = pm.PlayerObject.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 centre = car.position - right * off.x - fwd * off.z;
            float length = Grid.Length(Plan.Grid.Count);

            float yaw = 38f + 12f * Mathf.Sin((now - gridShownAt) * 0.12f);
            Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * fwd;
            float dist = 13f + length * 0.7f;
            Vector3 pos = centre + dir * dist + Vector3.up * (5f + length * 0.25f);
            Vector3 look = centre + Vector3.up * 0.5f;
            Vector3 camRight = Vector3.Cross(Vector3.up, (look - pos).normalized);
            look -= camRight * dist * 0.3f; // la parrilla, a la derecha de la pantalla
            // Se mueve el soporte de la cámara (como la introducción del juego) sin tocar la cámara.
            var rot = Quaternion.LookRotation(look - pos, Vector3.up);
            if (rig != cam.transform)
            {
                rot *= Quaternion.Inverse(cam.transform.localRotation);
                pos -= rot * cam.transform.localPosition;
            }
            rig.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = 50f;
        }

        static string GridStateText(Phase p)
        {
            switch (p)
            {
                case Phase.Menu:
                case Phase.Setup:
                case Phase.Garage:
                case Phase.Loading: return "cargando";
                case Phase.PreStage:
                case Phase.Ready: return "en la parrilla";
                case Phase.Racing: return "en carrera";
                case Phase.Finished: return "en meta";
                case Phase.Dnf: return "abandona";
            }
            return "";
        }

        /// <summary>
        /// Anfitrión: salida cuando todos están en la parrilla (y se ha visto unos segundos) o al
        /// agotarse el tiempo de espera.
        /// </summary>
        bool HostGridDue(float now)
        {
            if (gridShownAt < 0f) return false;
            if (now >= gridShownAt + GridTimeout) return true;
            if (now < gridShownAt + GridPreview) return false;
            foreach (var id in Participants())
                if (IsComing(id) && PhaseOf(id) < Phase.PreStage) return false;
            return true;
        }

        /// <summary>
        /// Con la orden de salida: termina la «introducción», entra en la espera de salida del juego
        /// (cámara detrás del coche y su cuenta atrás, sincronizada por SyncedStartPatch).
        /// </summary>
        void StartFromGrid()
        {
            gridStarted = true;
            try
            {
                var em = GameEntryPoint.EventManager;
                em.cameraManager.stageCamera.SetToWantedPositionImmediate();
                em.EndIntroCinematic();
                // El juego empieza a grabar la repetición en su pantalla previa, que aquí no se ve.
                GhostManager.Instance.InitializeRecording();
                if (gridScreen) gridScreen.Panel.IsBasePanel = false;
                em.preStageScreen.StartStageIgnoreRepairs();
            }
            catch (System.Exception e) { Plugin.Log.LogError("Salida desde la parrilla: " + e); }
        }
    }
}
