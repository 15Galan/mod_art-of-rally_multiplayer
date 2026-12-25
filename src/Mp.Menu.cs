using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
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
            TickEntryScreen();
            TickRoomScreen(now);
            TickAgainInMenu();
            TickConditionsScreen();
            TickGarageScreen(now);
            TickLineup(now);
            // Al entrar o salir de una sala se cambia entre la pantalla de entrada y la de sala.
            if (InRoom && EntryScreenOpen && roomScreen) panels.PopThenAddPanelAddToHistory(roomScreen.Panel);
            else if (!InRoom && RoomScreenOpen && entryScreen) panels.PopThenAddPanelAddToHistory(entryScreen.Panel);
            else if (!InRoom && confirm.IsOpen) panels.GoBack(); // p. ej. «¿expulsar…?» tras quedarse sin sala
            else if (!InRoom && (ConditionsScreenOpen || GarageScreenOpen)) panels.GoBack();
            // Invitado: el anfitrión ha empezado a elegir las condiciones (se le muestran al momento)
            // o ha cancelado (se vuelve a la sala).
            if (!IsHost && guestShowConditions && (RoomScreenOpen || top == panels.MainPanel))
            {
                guestShowConditions = false;
                ShowConditionsScreen();
            }
            else if (!IsHost && ConditionsScreenOpen && !GuestHostChoosing && Plan == null) panels.GoBack();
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
                && (idle || ConditionsScreenOpen))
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
            foreach (var b in main.GetComponentsInChildren<Button>(true))
            {
                if (b.name == "Time Attack (Button)") { timeAttackButton = b; break; }
                for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                    if (b.onClick.GetPersistentMethodName(i) == "SetTimeChaserGameMode") timeAttackButton = b;
            }
            Selectable anchor = timeAttackButton;
            if (!anchor) anchor = panels.OnlineEventsButton;
            if (!anchor || !anchor.gameObject.activeInHierarchy)
            {
                Plugin.Log.LogWarning("No se encontró el botón de contrarreloj en el menú principal.");
                return;
            }
            var label = anchor.transform.Find("LabelText")?.GetComponent<Text>() ?? anchor.GetComponentInChildren<Text>(true);
            if (label && label.font) MenuFont = label.font;

            if (Ui.Kit.Init(panels)) { BuildEntryScreen(); BuildRoomScreen(); BuildConditionsScreen(); BuildGarageScreen(); }
            if (!entryButton)
            {
                BuildEntry(anchor);
                Plugin.Log.LogInfo("Botón 'multijugador' añadido al menú principal.");
            }
        }

        void BuildEntry(Selectable anchor)
        {
            var source = (RectTransform)anchor.transform;
            var parent = (RectTransform)source.parent;
            var clone = Instantiate(source.gameObject, parent, false);
            clone.name = "Multijugador (Button)";

            // Fuera la lógica del botón original (y la traducción automática del texto).
            foreach (var c in clone.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is Graphic || c is CanvasRenderer || c is LayoutElement
                    || c is CanvasGroup || c is Mask || c is RectMask2D || c is LayoutGroup || c is ContentSizeFitter
                    || c is Shadow) continue;
                if (c is MonoBehaviour) DestroyImmediate(c);
            }
            entryButton = clone.AddComponent<CustomButton>();
            entryButton.transition = Selectable.Transition.None;
            entryButton.onClick = new Button.ButtonClickedEvent();
            entryButton.onClick.AddListener(OpenLobbyWindow);

            var text = clone.transform.Find("LabelText")?.GetComponent<Text>() ?? clone.GetComponentInChildren<Text>(true);
            if (text)
            {
                var srcText = source.Find("LabelText")?.GetComponent<Text>() ?? source.GetComponentInChildren<Text>(true);
                string sample = srcText ? srcText.text : "x";
                text.text = sample == sample.ToUpperInvariant() && sample != sample.ToLowerInvariant() ? "MULTIJUGADOR" : "multijugador";
                if (srcText) text.color = srcText.color;
            }

            var rect = (RectTransform)clone.transform;
            rect.SetSiblingIndex(source.GetSiblingIndex() + 1);
            var group = parent.GetComponent<LayoutGroup>();
            bool horizontal = group is HorizontalLayoutGroup;
            Selectable next = horizontal ? anchor.FindSelectableOnRight() : anchor.FindSelectableOnDown();
            if (!(group && group.enabled))
            {
                // Sin layout automático: colocar debajo y desplazar el resto de botones.
                float pitch = source.rect.height * 1.15f;
                if (next && next.transform.parent == parent)
                {
                    float d = source.localPosition.y - next.transform.localPosition.y;
                    if (d > 1f) pitch = d;
                }
                foreach (Transform child in parent)
                {
                    if (child == rect || child == source) continue;
                    if (child.localPosition.y < source.localPosition.y - 1f) child.localPosition += Vector3.down * pitch;
                }
                rect.localPosition = source.localPosition + Vector3.down * pitch;
            }
            else LayoutRebuilder.ForceRebuildLayoutImmediate(parent);

            // Navegación con mando / teclado.
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            var anchorNav = anchor.navigation;
            if (anchorNav.mode == Navigation.Mode.Explicit)
            {
                if (horizontal) { nav.selectOnLeft = anchor; nav.selectOnRight = next; anchorNav.selectOnRight = entryButton; }
                else { nav.selectOnUp = anchor; nav.selectOnDown = next; anchorNav.selectOnDown = entryButton; }
                anchor.navigation = anchorNav;
                if (next)
                {
                    var nn = next.navigation;
                    if (nn.mode == Navigation.Mode.Explicit)
                    {
                        if (horizontal && nn.selectOnLeft == anchor) nn.selectOnLeft = entryButton;
                        if (!horizontal && nn.selectOnUp == anchor) nn.selectOnUp = entryButton;
                        next.navigation = nn;
                    }
                }
                entryButton.navigation = nav;
            }
            else entryButton.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            try { entryButton.OnDeselect(null); } catch { }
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
                Plugin.Log.LogError("No se pudo preparar el garaje: " + e);
                ShowNotice("No se pudo abrir el garaje.", 8f);
            }
            finally { applying = false; }
        }
    }
}
