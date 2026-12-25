using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>Pantalla de confirmación «sí / no», como la de salir del juego.</summary>
    internal sealed class KitConfirm
    {
        KitScreen screen;
        Text question, detail;
        KitButton yes, no;
        RectTransform detailSpace;
        Action onYes;
        bool closeOnYes = true;

        internal bool IsOpen => screen && screen.IsTop;

        void Build()
        {
            screen = KitScreen.Create("Multiplayer Confirm", "");
            question = screen.Title;
            // Texto opcional bajo el título (p. ej. qué cambia), con un hueco antes de los botones.
            detail = Kit.Text(screen.Column, Kit.TextKind.Body, "", "Detail");
            detail.rectTransform.sizeDelta = new Vector2(1000f, 40f);
            detail.alignment = TextAnchor.MiddleLeft;
            detail.horizontalOverflow = HorizontalWrapMode.Wrap;
            detail.verticalOverflow = VerticalWrapMode.Overflow;
            detailSpace = KitScreen.Section(screen.Column, "Detail Space", 10f, 30f, false);
            yes = KitButton.Create(screen.Column, "sí", Accept);
            no = KitButton.Create(screen.Column, "no", () => screen.Close());
            KitScreen.LinkVertical(new Selectable[] { yes, no });
        }

        /// <param name="noText">Texto del segundo botón («no» si es null; sin botón si es "").</param>
        /// <param name="detailText">Texto normal bajo la pregunta; sin él, solo la pregunta.</param>
        /// <param name="closeOnYes">Si es false, la pantalla sigue abierta al aceptar (ver <see cref="Change"/>).</param>
        internal void Ask(string text, string yesText, Action accepted, string noText = null, string detailText = null,
            bool closeOnYes = true)
        {
            if (!screen) Build();
            Set(text, yesText, accepted, noText, detailText, closeOnYes);
            screen.Push(no.gameObject); // por defecto «no», como el juego
        }

        /// <summary>
        /// Cambia el contenido de la pantalla ya abierta (p. ej. el resultado de lo que se ha
        /// aceptado), sin cerrarla y volverla a abrir.
        /// </summary>
        internal void Change(string text, string yesText, Action accepted, string noText = null, string detailText = null,
            bool closeOnYes = true)
        {
            if (!screen) return;
            Set(text, yesText, accepted, noText, detailText, closeOnYes);
            if (IsOpen) EventSystem.current?.SetSelectedGameObject(no.gameObject);
        }

        /// <summary>Solo el texto, sin botones (p. ej. mientras se espera algo).</summary>
        internal void Wait(string text, string detailText)
        {
            if (!screen) return;
            Set(text, null, null, null, detailText, true);
            yes.gameObject.SetActive(false);
            no.gameObject.SetActive(false);
        }

        void Set(string text, string yesText, Action accepted, string noText, string detailText, bool closeOnYes)
        {
            question.text = text;
            detail.text = detailText ?? "";
            detail.gameObject.SetActive(!string.IsNullOrEmpty(detailText));
            detailSpace.gameObject.SetActive(!string.IsNullOrEmpty(detailText));
            yes.Text = yesText ?? "sí";
            no.Text = noText ?? "no";
            yes.gameObject.SetActive(true);
            no.gameObject.SetActive(noText != ""); // "" = sin segundo botón
            KitScreen.LinkVertical(new Selectable[] { yes, no });
            onYes = accepted;
            this.closeOnYes = closeOnYes;
        }

        void Accept()
        {
            var a = onYes;
            onYes = null;
            if (closeOnYes) screen.Close();
            a?.Invoke();
        }
    }
}
