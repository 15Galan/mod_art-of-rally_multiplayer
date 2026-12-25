using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Campo de texto clonado del de inicio de sesión de CurseForge. Mientras se escribe,
    /// desactiva el botón «atrás» del juego para que borrar o pulsar teclas no cierre la pantalla.
    /// </summary>
    internal sealed class KitInput : MonoBehaviour
    {
        InputField field;
        Text placeholder;
        bool blockingBack;

        internal Action<string> Submitted;
        internal Func<char, char> Filter;   // devuelve '\0' para rechazar el carácter

        internal InputField Field => field;

        internal string Text
        {
            get => field.text;
            set => field.text = value ?? "";
        }

        internal static KitInput Create(Transform parent, string placeholderText, int maxLength, Action<string> submitted)
        {
            var go = Kit.Clone(Kit.InputTemplate, parent, "Campo " + placeholderText);
            var k = go.AddComponent<KitInput>();
            k.field = go.GetComponent<InputField>();
            var ph = go.transform.Find("Placeholder");
            k.placeholder = ph ? ph.GetComponent<Text>() : null;
            if (k.placeholder) k.placeholder.text = placeholderText;
            k.field.text = "";
            k.field.characterLimit = maxLength;
            k.field.lineType = InputField.LineType.SingleLine;
            k.field.contentType = InputField.ContentType.Standard;
            k.field.navigation = new Navigation { mode = Navigation.Mode.None };
            k.field.onValidateInput = (text, pos, c) => k.Filter != null ? k.Filter(c) : c;
            k.field.onEndEdit.AddListener(k.OnEndEdit);
            k.Submitted = submitted;
            return k;
        }

        void OnEndEdit(string text)
        {
            // onEndEdit también salta al perder el foco: solo cuenta como envío con Intro.
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submitted?.Invoke(text);
        }

        void Update()
        {
            var pm = Kit.Panels;
            bool focused = field && field.isFocused;
            if (focused == blockingBack || !pm) return;
            blockingBack = focused;
            pm.SetBackButtonActive(!focused);
        }

        void OnDisable()
        {
            if (!blockingBack) return;
            blockingBack = false;
            if (Kit.Panels) Kit.Panels.SetBackButtonActive(true);
        }

        internal void Focus()
        {
            if (!field) return;
            EventSystem.current?.SetSelectedGameObject(field.gameObject);
            field.ActivateInputField();
        }
    }
}
