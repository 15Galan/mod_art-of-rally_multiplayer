using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>
    /// Botón con el comportamiento de los del juego (CustomButton: color al seleccionar y sonidos),
    /// más selección al pasar el ratón y aspecto de desactivado.
    /// </summary>
    internal sealed class KitButton : CustomButton
    {
        Text label;
        bool selected; // estado propio: durante OnDeselect el EventSystem aún lo da por seleccionado

        internal Text Label => label ? label : (label = transform.Find("LabelText").GetComponent<Text>());

        internal string Text
        {
            get => Label.text;
            set => Label.text = value;
        }

        internal static KitButton Create(Transform parent, string text, Action onClick, float width = -1f)
        {
            var go = Kit.Clone(Kit.ButtonTemplate, parent, "Button " + text);
            var b = go.AddComponent<KitButton>();
            b.Text = text;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            if (width > 0f) Kit.Size(go, width, 40f);
            b.Refresh();
            return b;
        }

        protected override void Start()
        {
            base.Start();
            Refresh();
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

        internal void SetEnabled(bool on)
        {
            if (interactable == on) return;
            interactable = on;
            if (!on && EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject)
                EventSystem.current.SetSelectedGameObject(null);
            Refresh();
        }

        internal void Refresh()
        {
            if (!Label) return;
            Label.color = !interactable ? Kit.Disabled : selected ? Kit.Selected : Kit.Deselected;
        }

        public override void OnSelect(BaseEventData eventData)
        {
            if (!interactable) return;
            base.OnSelect(eventData);
            selected = true;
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
            if (interactable && EventSystem.current) EventSystem.current.SetSelectedGameObject(gameObject);
        }
    }
}
