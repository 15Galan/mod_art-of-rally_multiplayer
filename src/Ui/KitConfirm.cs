using System;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>Pantalla de confirmación «sí / no», como la de salir del juego.</summary>
    internal sealed class KitConfirm
    {
        KitScreen screen;
        Text question;
        KitButton yes, no;
        Action onYes;

        internal bool IsOpen => screen && screen.IsTop;

        void Build()
        {
            screen = KitScreen.Create("Multijugador Confirmar", "");
            question = screen.Title;
            yes = KitButton.Create(screen.Column, "sí", Accept);
            no = KitButton.Create(screen.Column, "no", () => screen.Close());
            KitScreen.LinkVertical(new Selectable[] { yes, no });
        }

        internal void Ask(string text, string yesText, Action accepted)
        {
            if (!screen) Build();
            question.text = text;
            yes.Text = yesText ?? "sí";
            onYes = accepted;
            screen.Push(no.gameObject); // por defecto «no», como el juego
        }

        void Accept()
        {
            var a = onYes;
            onYes = null;
            screen.Close();
            a?.Invoke();
        }
    }
}
