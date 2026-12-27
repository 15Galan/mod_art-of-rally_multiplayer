using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    public sealed partial class Mp
    {
        PanelManager panels;
        CustomButton entryButton;
        Button timeAttackButton;
        float nextMenuSearch;
        internal static Font MenuFont;
        bool applying;

        void ResetMenuRefs()
        {
            panels = null;
            entryButton = null;
            timeAttackButton = null;
            nextMenuSearch = 0;
            ResetSinglePlayerRefs();
            applying = false;
        }

        internal bool InMainMenuScene => SceneManager.GetActiveScene().buildIndex == MainMenuScene;

        Panel TopPanel()
        {
            if (!panels || panels.IsPanelStackEmpty()) return null;
            return panels.Peek();
        }

        internal bool LobbyWindowOpen => ModScreenOpen;
        internal bool OnMainPanel => panels && TopPanel() == panels.MainPanel;
        bool OnTimeAttackPanel => panels && TopPanel() == panels.TimeAttackPanel;

        void TickMenu(float now)
        {
            if (!InMainMenuScene) return;
            if (!entryButton || !roomScreen)
            {
                if (now < nextMenuSearch) return;
                nextMenuSearch = now + 0.5f;
                panels = FindObjectOfType<PanelManager>();
                if (!panels || !panels.MainPanel || !panels.MainPanel.gameObject.activeInHierarchy) return;
                if (panels.IsPanelStackEmpty()) return;
                Install();
                if (!entryButton) return;
            }

            // De vuelta de una carrera, a la sala (si se sigue en ella).
            // El juego, al volver de una contrarreloj, abre su selección de tramo: se cierra.
            if (reopenRoom && InRoom && OnTimeAttackPanel) panels.GoBack();
            if (reopenRoom && (!InRoom || TopPanel() == panels.MainPanel))
            {
                reopenRoom = false;
                if (InRoom) OpenLobbyWindow();
            }

            var top = TopPanel();
            // En el menú principal o en la sala (no en las condiciones ni en el garaje).
            bool idle = top == panels.MainPanel || EntryScreenOpen || RoomScreenOpen;
            TickSinglePlayerStack();
            TickMainMenuSelection();
            TickUpdatePrompt();
            TickEntryScreen();
            TickRoomScreen(now);
            TickAgainInMenu();
            TickConditionsScreen();
            TickRallyScreen();
            TickGarageScreen(now);
            TickLineup(now);
            TickPodiumOpen();
            TickPodium(now);
            // Al entrar o salir de una sala se cambia entre la pantalla de entrada y la de sala.
            if (InRoom && EntryScreenOpen && roomScreen) panels.PopThenAddPanelAddToHistory(roomScreen.Panel);
            else if (!InRoom && RoomScreenOpen && entryScreen) panels.PopThenAddPanelAddToHistory(entryScreen.Panel);
            else if (!InRoom && confirm.IsOpen) panels.GoBack(); // p. ej. «¿expulsar…?» tras quedarse sin sala
            else if (!InRoom && (ConditionsScreenOpen || RallyScreenOpen || RallyStageScreenOpen || GarageScreenOpen)) panels.GoBack();
            // Invitado: el anfitrión ha empezado a elegir las condiciones (se le muestran al momento)
            // o ha cancelado (se vuelve a la sala).
            if (!IsHost && guestShowConditions && (RoomScreenOpen || top == panels.MainPanel))
            {
                guestShowConditions = false;
                if (guestSetupMode == GameModeKind.Rally) ShowRallyScreen();
                else ShowConditionsScreen();
            }
            else if (!IsHost && (ConditionsScreenOpen || RallyScreenOpen || RallyStageScreenOpen) && !GuestHostChoosing && Plan == null) panels.GoBack();
            // El anfitrión ha cancelado la carrera: fuera del garaje.
            else if (!IsHost && GarageScreenOpen && Plan == null) panels.GoBack();

            // El anfitrión ha vuelto atrás sin cargar el tramo: se cancela.
            if (IsHost && HostSettingUp && idle && !applying)
            {
                HostSettingUp = false;
                LocalPhase = Phase.Menu;
                if (Plan != null || setupRaceId != 0)
                    Broadcast(Packet.Build(Msg.Cancel, w => w.Write(Plan?.RaceId ?? setupRaceId)), true);
                Plan = null;
                SendStateNow();
            }
            // Invitado que sale del garaje: deja de contar como participante.
            if (!IsHost && LocalPhase == Phase.Garage && idle && !applying)
            {
                LocalPhase = Phase.Menu;
                SendStateNow();
            }

            // Invitado: aplicar el tramo del anfitrión y llevarle al garaje.
            if (!IsHost && InRoom && pendingApply && Plan != null && !applying
                && (idle || ConditionsScreenOpen || RallyScreenOpen || RallyStageScreenOpen))
            {
                pendingApply = false;
                ApplyPlan(Plan);
            }
        }

        // ---------------------------------------------------------- instalación

        void Install()
        {
            var main = panels.MainPanel;
            timeAttackButton = null;
            // Si ya se ha creado «un jugador», el botón de contrarreloj está en esa pantalla.
            var buttons = new List<Button>(main.GetComponentsInChildren<Button>(true));
            if (singleScreen) buttons.AddRange(singleScreen.GetComponentsInChildren<Button>(true));
            foreach (var b in buttons)
            {
                if (b.name == "Time Attack (Button)") { timeAttackButton = b; break; }
                for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                    if (b.onClick.GetPersistentMethodName(i) == "SetTimeChaserGameMode") timeAttackButton = b;
            }
            Selectable anchor = timeAttackButton;
            if (!anchor) anchor = panels.OnlineEventsButton;
            if (!anchor || !anchor.gameObject.activeInHierarchy)
            {
                Plugin.Log.LogWarning("Time attack button not found in the main menu.");
                return;
            }
            var label = anchor.transform.Find("LabelText")?.GetComponent<Text>() ?? anchor.GetComponentInChildren<Text>(true);
            if (label && label.font) MenuFont = label.font;

            if (Ui.Kit.Init(panels))
            {
                BuildEntryScreen(); BuildRoomScreen(); BuildConditionsScreen(); BuildGarageScreen();
                if (!singleScreen) BuildSinglePlayer();
            }
            if (!entryButton)
            {
                // Debajo de «un jugador»; si no se ha podido crear, debajo de «contrarreloj».
                Selectable after = singleButton ? singleButton : anchor;
                var column = after.transform.parent;
                entryButton = CloneMenuButton(after, column, after.transform.GetSiblingIndex() + 1,
                    "Multiplayer (Button)", "multijugador", OpenLobbyWindow);
                LinkMenuColumn(column);
                Plugin.Log.LogInfo("'multijugador' button added to the main menu.");
            }
        }

        /// <summary>
        /// Copia un botón del menú del juego (mismo aspecto, sin su lógica ni su traducción
        /// automática) y lo coloca en <paramref name="column"/>, en la posición dada.
        /// </summary>
        static CustomButton CloneMenuButton(Selectable source, Transform column, int siblingIndex,
            string name, string label, UnityAction onClick)
        {
            var clone = Instantiate(source.gameObject, column, false);
            clone.name = name;

            // Fuera la lógica del botón original (y la traducción automática del texto).
            foreach (var c in clone.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is Graphic || c is CanvasRenderer || c is LayoutElement
                    || c is CanvasGroup || c is Mask || c is RectMask2D || c is LayoutGroup || c is ContentSizeFitter
                    || c is Shadow) continue;
                if (c is MonoBehaviour) DestroyImmediate(c);
            }
            var button = clone.AddComponent<CustomButton>();
            button.transition = Selectable.Transition.None;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(onClick);

            var text = clone.transform.Find("LabelText")?.GetComponent<Text>() ?? clone.GetComponentInChildren<Text>(true);
            if (text)
            {
                var srcText = source.transform.Find("LabelText")?.GetComponent<Text>() ?? source.GetComponentInChildren<Text>(true);
                string sample = srcText ? srcText.text : "x";
                text.text = sample == sample.ToUpperInvariant() && sample != sample.ToLowerInvariant() ? label.ToUpperInvariant() : label;
                if (srcText) text.color = srcText.color;
            }

            clone.transform.SetSiblingIndex(siblingIndex);
            var group = column.GetComponent<LayoutGroup>();
            if (group && group.enabled) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)column);
            else Plugin.Log.LogWarning($"Menu column '{column.name}' has no layout: '{name}' may overlap other buttons.");
            try { button.OnDeselect(null); } catch { }
            return button;
        }

        /// <summary>
        /// Navegación con mando y teclado de una columna del menú: arriba y abajo en el orden de
        /// los botones, dando la vuelta como el menú del juego.
        /// </summary>
        static void LinkMenuColumn(Transform column)
        {
            var items = new List<Selectable>();
            foreach (Transform child in column)
            {
                var s = child.GetComponent<Selectable>();
                if (s) items.Add(s);
            }
            Ui.KitScreen.LinkVertical(items, wrap: true);
        }

        // ---------------------------------------------------------- acciones

        internal void OpenLobbyWindow()
        {
            if (!panels || !Ui.Kit.Ready) return;
            if (InRoom) ShowRoomScreen(); else ShowEntryScreen();
        }

        /// <summary>
        /// Prepara los datos de la contrarreloj con el plan (sin pasar por su menú, que desvelaría
        /// el tramo) y abre el garaje.
        /// </summary>
        void ApplyPlan(RacePlan plan)
        {
            if (!panels || plan == null) return;
            if (!ResolveIndexes(plan, out _, out _, out string problem))
            {
                Error = problem;
                ShowNotice(problem, 10f);
                return;
            }
            applying = true;
            try
            {
                panels.SetTimeChaserGameMode();
                var rd = GameModeManager.GetRallyDataCurrentGameMode();
                rd.ResetRallyData();
                rd.SetStageCount(1);
                CarManager.SetChosenClass(plan.CarClass);
                EnforcePlan(plan);
                LocalPhase = Phase.Garage;
                GarageReady = false;
                SendStateNow();
                ShowGarageScreen();
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Could not set up the garage: " + e);
                ShowNotice("No se pudo abrir el garaje.", 8f);
            }
            finally { applying = false; }
        }
    }
}
