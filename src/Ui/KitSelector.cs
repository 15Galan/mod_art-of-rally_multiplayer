using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>
    /// Selector «etiqueta  ‹ › valor» como los del menú de contrarreloj. Recibe izquierda/derecha
    /// del propio juego (IControllerEventHandler, con los controles que tenga configurados el
    /// jugador) y también clics de ratón. En modo de solo lectura muestra el valor sin flechas.
    /// </summary>
    internal sealed class KitSelector : Selectable, IControllerEventHandler, IPointerClickHandler
    {
        Text label, value;
        Image left, right;
        readonly List<string> options = new List<string>();
        int index;
        bool readOnly;
        bool selected;

        /// <summary>Se llama con el nuevo índice cuando el jugador cambia el valor.</summary>
        internal Action<int> Changed;

        internal int Index => index;
        internal int Count => options.Count;
        internal string Value => index >= 0 && index < options.Count ? options[index] : "";

        internal static KitSelector Create(Transform parent, string labelText, IList<string> values, int index, Action<int> changed)
        {
            var go = Kit.Clone(Kit.SelectorTemplate, parent, "Selector " + labelText);
            var s = go.AddComponent<KitSelector>();
            s.Bind();
            s.transition = Transition.None;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            s.label.text = labelText;
            s.Changed = changed;
            s.SetOptions(values, index);
            return s;
        }

        void Bind()
        {
            if (label) return;
            label = transform.Find("LabelText").GetComponent<Text>();
            value = transform.Find("InteractiveText").GetComponent<Text>();
            left = transform.Find("LArrow").GetComponent<Image>();
            right = transform.Find("RArrow").GetComponent<Image>();
            var info = transform.Find("InfoText");
            if (info) info.gameObject.SetActive(false);
            // Que los clics lleguen al selector entero, no a las piezas.
            label.raycastTarget = value.raycastTarget = left.raycastTarget = right.raycastTarget = false;
            if (!GetComponent<Graphic>())
            {
                var hit = gameObject.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
            }
        }

        /// <summary>Cambia la lista de valores sin avisar a Changed.</summary>
        internal void SetOptions(IList<string> values, int newIndex)
        {
            options.Clear();
            if (values != null) options.AddRange(values);
            index = options.Count == 0 ? 0 : Mathf.Clamp(newIndex, 0, options.Count - 1);
            Refresh();
        }

        /// <summary>Selecciona un valor sin avisar a Changed (p. ej. al recibirlo del anfitrión).</summary>
        internal void SetIndex(int newIndex)
        {
            index = options.Count == 0 ? 0 : Mathf.Clamp(newIndex, 0, options.Count - 1);
            Refresh();
        }

        internal bool ReadOnly
        {
            get => readOnly;
            set { readOnly = value; Refresh(); }
        }

        /// <summary>
        /// Acerca las flechas y el valor a la etiqueta: valueX es el centro del valor (en la
        /// contrarreloj, 620) y width el ancho total del selector.
        /// </summary>
        internal void SetValueColumn(float valueX, float width)
        {
            Bind();
            float shift = valueX - value.rectTransform.anchoredPosition.x;
            foreach (var g in new Graphic[] { left, right, value })
                g.rectTransform.anchoredPosition += new Vector2(shift, 0f);
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
        }

        internal string Label
        {
            get => label.text;
            set => label.text = value;
        }

        void Step(int delta)
        {
            if (readOnly || !IsInteractable() || options.Count == 0) return;
            int next = index + delta;
            if (next < 0 || next >= options.Count) return;
            index = next;
            AudioController.Play("click_next_prev");
            Refresh();
            Changed?.Invoke(index);
        }

        internal void Refresh()
        {
            Bind();
            value.text = Value;
            // Según el propio selector, no su pantalla: una pantalla tapada por otra deja de ser
            // interactiva, y lo que se pintara entonces se quedaría en gris al volver a ella.
            bool active = !readOnly && interactable;
            left.enabled = active && index > 0;
            right.enabled = active && index < options.Count - 1;
            Color c = !interactable ? Kit.Disabled : selected && !readOnly ? Kit.Selected : Kit.Deselected;
            label.color = value.color = left.color = right.color = c;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            StyleManager.onDarkModeChanged += OnDarkMode;
            if (label) Refresh();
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
            AudioController.Play("click_natural");
            Refresh();
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            base.OnDeselect(eventData);
            selected = false;
            Refresh();
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsInteractable() && EventSystem.current) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        /// <summary>Clic: a la izquierda del centro del valor retrocede; en el resto avanza.</summary>
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out Vector2 p)) return;
            float x = p.x + rt.pivot.x * rt.rect.width; // desde el borde izquierdo
            float centre = value.rectTransform.anchoredPosition.x;
            Step(x > left.rectTransform.anchoredPosition.x - 20f && x < centre ? -1 : 1);
        }

        // Eventos del juego (PanelManager los envía al objeto seleccionado).
        public void LeftSelectedEvent() => Step(-1);
        public void RightSelectedEvent() => Step(1);
        public void ShuffleButtonEvent() { }
        public void ProfileButtonEvent() { }
        public void ModInfoButtonEvent() { }
    }
}
