using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>
    /// Número de varias cifras («etiqueta  ‹ 4 8 2 7 ›»), hecho con un selector del juego.
    /// Izquierda y derecha cambian la cifra marcada y «aceptar» pasa a la siguiente (con la última
    /// se da por escrito). Con el teclado también se puede teclear directamente.
    /// </summary>
    internal sealed class KitCode : Selectable, IControllerEventHandler, ISubmitHandler
    {
        Text label, value;
        Image left, right;
        int[] digits;
        int cursor;
        bool selected;

        /// <summary>Se llama con el número al aceptar la última cifra.</summary>
        internal Action<int> Submitted;

        internal int Value
        {
            get { int v = 0; foreach (int d in digits) v = v * 10 + d; return v; }
        }

        internal static KitCode Create(Transform parent, string labelText, int length, Action<int> submitted)
        {
            var go = Kit.Clone(Kit.SelectorTemplate, parent, "Code " + labelText);
            var c = go.AddComponent<KitCode>();
            c.digits = new int[length];
            c.Submitted = submitted;
            c.Bind();
            c.label.text = labelText;
            c.transition = Transition.None;
            c.navigation = new Navigation { mode = Navigation.Mode.None };
            c.Refresh();
            return c;
        }

        void Bind()
        {
            label = transform.Find("LabelText").GetComponent<Text>();
            value = transform.Find("InteractiveText").GetComponent<Text>();
            left = transform.Find("LArrow").GetComponent<Image>();
            right = transform.Find("RArrow").GetComponent<Image>();
            var info = transform.Find("InfoText");
            if (info) info.gameObject.SetActive(false);
            value.supportRichText = true; // la cifra marcada va en otro color
        }

        void Refresh()
        {
            if (!value) return;
            Color c = !interactable ? Kit.Disabled : selected ? Kit.Selected : Kit.Deselected;
            label.color = left.color = right.color = c;
            left.enabled = right.enabled = interactable && selected;
            bool mark = interactable && selected;
            value.color = mark ? Kit.Deselected : c;
            string on = "<color=#" + ColorUtility.ToHtmlStringRGBA(Kit.Selected) + ">";
            var parts = new string[digits.Length];
            for (int i = 0; i < digits.Length; i++)
                parts[i] = mark && i == cursor ? on + digits[i] + "</color>" : digits[i].ToString();
            value.text = string.Join("  ", parts);
        }

        void Step(int delta)
        {
            if (!IsInteractable()) return;
            digits[cursor] = (digits[cursor] + delta + 10) % 10; // del 9 al 0 y al revés
            AudioController.Play("click_next_prev");
            Refresh();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (!IsInteractable()) return;
            AudioController.Play("click_next_prev");
            bool last = cursor == digits.Length - 1;
            cursor = last ? 0 : cursor + 1;
            Refresh();
            if (last) Submitted?.Invoke(Value);
        }

        void Update()
        {
            if (!selected || !IsInteractable() || !Input.anyKeyDown) return;
            foreach (char c in Input.inputString)
            {
                if (c < '0' || c > '9') continue;
                digits[cursor] = c - '0';
                cursor = (cursor + 1) % digits.Length;
                Refresh();
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            StyleManager.onDarkModeChanged += OnDarkMode;
            Refresh();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            StyleManager.onDarkModeChanged -= OnDarkMode;
        }

        void OnDarkMode(bool _) => Refresh();

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            selected = true;
            cursor = 0;
            AudioController.Play("click_natural");
            Refresh();
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            base.OnDeselect(eventData);
            selected = false;
            Refresh();
        }

        // Eventos del juego (PanelManager los envía al objeto seleccionado).
        public void LeftSelectedEvent() => Step(-1);
        public void RightSelectedEvent() => Step(1);
        public void ShuffleButtonEvent() { }
        public void ProfileButtonEvent() { }
        public void ModInfoButtonEvent() { }
    }
}
