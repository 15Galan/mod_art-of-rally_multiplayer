using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    public sealed partial class Mp
    {
        PanelManager panels;
        Panel lobbyPanel;
        CanvasGroup lobbyCanvas;
        CustomButton entryButton;
        Button timeAttackButton;
        float nextMenuSearch;
        internal static Font MenuFont;
        bool applying;

        void ResetMenuRefs()
        {
            panels = null;
            lobbyPanel = null;
            lobbyCanvas = null;
            entryButton = null;
            timeAttackButton = null;
            nextMenuSearch = 0;
            applying = false;
            blockingBack = false;
        }

        internal bool InMainMenuScene => SceneManager.GetActiveScene().buildIndex == MainMenuScene;

        Panel TopPanel()
        {
            if (!panels || panels.IsPanelStackEmpty()) return null;
            return panels.Peek();
        }

        internal bool LobbyWindowOpen => lobbyPanel && TopPanel() == lobbyPanel || ModScreenOpen;
        internal bool OnMainPanel => panels && TopPanel() == panels.MainPanel;
        bool OnTimeAttackPanel => panels && TopPanel() == panels.TimeAttackPanel;

        void TickMenu(float now)
        {
            if (!InMainMenuScene) return;
            if (!entryButton || !lobbyPanel)
            {
                if (now < nextMenuSearch) return;
                nextMenuSearch = now + 0.5f;
                panels = FindObjectOfType<PanelManager>();
                if (!panels || !panels.MainPanel || !panels.MainPanel.gameObject.activeInHierarchy) return;
                if (panels.IsPanelStackEmpty()) return;
                Install();
                if (!entryButton) return;
            }

            bool open = LobbyWindowOpen;
            if (lobbyCanvas && lobbyCanvas.blocksRaycasts != open)
                lobbyCanvas.blocksRaycasts = lobbyCanvas.interactable = open;

            var top = TopPanel();
            bool idle = top == panels.MainPanel || top == lobbyPanel || ModScreenOpen;
            TickEntryScreen();
            TickRoomScreen(now);
            // Al entrar o salir de una sala se cambia entre la pantalla de entrada y la de sala.
            if (InRoom && EntryScreenOpen && roomScreen) panels.PopThenAddPanelAddToHistory(roomScreen.Panel);
            else if (!InRoom && RoomScreenOpen && entryScreen) panels.PopThenAddPanelAddToHistory(entryScreen.Panel);
            else if (!InRoom && confirm.IsOpen) panels.GoBack(); // p. ej. «¿expulsar…?» tras quedarse sin sala

            // El anfitrión ha vuelto atrás sin cargar el tramo: se cancela.
            if (IsHost && HostSettingUp && idle)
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
                && (idle || top == panels.TimeAttackPanel))
            {
                pendingApply = false;
                StartCoroutine(GuestApplyPlan(Plan));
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

            BuildLobbyPanel(main);
            if (Ui.Kit.Init(panels)) { BuildEntryScreen(); BuildRoomScreen(); }
            BuildEntry(anchor);
            Plugin.Log.LogInfo("Botón 'multijugador' añadido al menú principal.");
        }

        void BuildLobbyPanel(Panel main)
        {
            var go = new GameObject("Multijugador Panel", typeof(RectTransform));
            go.layer = main.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(main.transform.parent, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();
            lobbyCanvas = go.AddComponent<CanvasGroup>();
            lobbyCanvas.alpha = 0f;
            lobbyCanvas.blocksRaycasts = lobbyCanvas.interactable = false;
            var blocker = go.AddComponent<Image>();
            blocker.color = new Color(0, 0, 0, 0); // bloquea clics al menú de detrás
            lobbyPanel = go.AddComponent<Panel>();
            lobbyPanel.StageBackground = Panel.STAGE_BACKGROUND.NONE;
            lobbyPanel.AlwaysResetLastSelected = true;
            lobbyPanel.OnPanelPushedEvent = new UnityEvent();
            lobbyPanel.OnPanelPoppedEvent = new UnityEvent();
            lobbyPanel.OnPanelPushedEvent.AddListener(() => { ForceFriendsRefresh(); Error = null; });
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
            if (!panels || !lobbyPanel) return;
            if (Ui.Kit.Ready) { if (InRoom) ShowRoomScreen(); else ShowEntryScreen(); return; }
            if (TopPanel() == lobbyPanel) return;
            EventSystem.current?.SetSelectedGameObject(null);
            panels.AddPanelAddToHistory(lobbyPanel);
        }

        internal void CloseLobbyWindow()
        {
            if (LobbyWindowOpen) panels.GoBack();
        }

        /// <summary>Abre el menú normal de contrarreloj (país, tramo, clima, categoría).</summary>
        void OpenTimeAttackFromMenu()
        {
            if (!panels) return;
            for (int i = 0; i < 3 && (TopPanel() == lobbyPanel || ModScreenOpen); i++) panels.GoBack();
            if (TopPanel() == panels.TimeAttackPanel) return;
            if (timeAttackButton && timeAttackButton.isActiveAndEnabled)
            {
                timeAttackButton.onClick.Invoke();
                if (TopPanel() == panels.TimeAttackPanel) return;
            }
            // Alternativa: lo mismo que hace el juego al volver de una contrarreloj.
            panels.SetTimeChaserGameMode();
            panels.TimeAttackPanel.GetComponentInChildren<TimeChaserModeSetup>(true).Init();
            panels.MoveCameraToCareer();
            panels.AddPanelAddToHistory(panels.TimeAttackPanel);
        }

        /// <summary>Invitado: selecciona el tramo del anfitrión y pasa al garaje.</summary>
        IEnumerator GuestApplyPlan(RacePlan plan)
        {
            applying = true;
            try
            {
                if (!ResolveIndexes(plan, out int stageIdx, out int weatherIdx, out string problem))
                {
                    Error = problem;
                    ShowNotice(problem, 10f);
                    yield break;
                }
                TimeChaserSettings.SaveIndexes(plan.Area, stageIdx, weatherIdx, plan.CarClass);
                OpenTimeAttackFromMenu();
                yield return null;
                yield return new WaitForSecondsRealtime(0.35f);
                if (Plan != plan) yield break;

                var setup = panels ? panels.TimeAttackPanel.GetComponentInChildren<TimeChaserModeSetup>(true) : null;
                if (!setup || TopPanel() != panels.TimeAttackPanel)
                {
                    ShowNotice("Abre contrarreloj y elige coche: el tramo ya está seleccionado.", 10f);
                    yield break;
                }
                TimeChaserSettings.SaveIndexes(plan.Area, stageIdx, weatherIdx, plan.CarClass);
                setup.Init();
                setup.SaveStageConfiguration();
                yield return null;

                // Confirmar como si el jugador pulsara ENTER: pasa al garaje.
                var target = setup.StagesButton ? setup.StagesButton.gameObject : setup.AreaButton.gameObject;
                EventSystem.current?.SetSelectedGameObject(target);
                ExecuteEvents.Execute(target, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                LocalPhase = Phase.Garage;
                SendStateNow();
                yield return new WaitForSecondsRealtime(0.5f);
                if (TopPanel() == panels.TimeAttackPanel)
                    ShowNotice("Pulsa ENTER para pasar al garaje (el tramo ya está elegido).", 10f);
            }
            finally { applying = false; }
        }
    }
}
