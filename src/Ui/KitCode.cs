using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>
    /// Número corto en cifras grandes, como un PIN. Con el teclado se teclea y se envía solo al
    /// completarlo; con el mando, arriba y abajo cambian la cifra, izquierda y derecha pasan de una
    /// a otra y «aceptar» lo envía. Usa las cuatro direcciones: tiene que ir solo en su pantalla.
    /// </summary>
    internal sealed class KitCode : Selectable, ISubmitHandler
    {
        const int Empty = -1;
        const float DigitWidth = 90f, DigitHeight = 90f;

        Text[] texts;
        int[] digits;
        RectTransform up, down;
        int cursor;
        bool sent;      // ya se ha enviado: al teclear se empieza uno nuevo

        /// <summary>Se llama con el número completo.</summary>
        internal Action<int> Submitted;
        /// <summary>Mientras es true no se puede cambiar (p. ej. durante la búsqueda).</summary>
        internal bool Locked;

        internal static KitCode Create(Transform parent, int length, Action<int> submitted)
        {
            var rt = KitScreen.Section(parent, "Code", length * DigitWidth, DigitHeight, true);
            var c = rt.gameObject.AddComponent<KitCode>();
            c.transition = Transition.None;
            c.navigation = new Navigation { mode = Navigation.Mode.None };
            c.Submitted = submitted;
            c.digits = new int[length];
            c.texts = new Text[length];
            for (int i = 0; i < length; i++)
            {
                var t = Kit.Text(rt, Kit.TextKind.Title, "", "Digit " + i);
                t.rectTransform.sizeDelta = new Vector2(DigitWidth, DigitHeight);
                t.alignment = TextAnchor.MiddleCenter;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                c.texts[i] = t;
            }
            c.up = Arrow("Up", -90f);
            c.down = Arrow("Down", 90f);
            c.Clear();
            return c;

            // Las flechas de los selectores del juego, giradas.
            RectTransform Arrow(string name, float angle)
            {
                var go = Kit.Clone(Kit.SelectorTemplate.transform.Find("LArrow").gameObject, rt, name);
                go.GetComponent<Image>().enabled = true;
                var a = (RectTransform)go.transform;
                a.localRotation = Quaternion.Euler(0f, 0f, angle);
                return a;
            }
        }

        internal void Clear()
        {
            for (int i = 0; i < digits.Length; i++) digits[i] = Empty;
            cursor = 0;
            sent = false;
            Refresh();
        }

        int FirstEmpty => Array.IndexOf(digits, Empty);

        void Send()
        {
            int v = 0;
            foreach (int d in digits) v = v * 10 + d;
            sent = true;
            cursor = 0;
            Refresh();
            Submitted?.Invoke(v);
        }

        void Refresh()
        {
            Color normal = Locked ? Kit.Disabled : Kit.Deselected;
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i].text = digits[i] == Empty ? "–" : digits[i].ToString();
                texts[i].color = !Locked && i == cursor ? Kit.Selected : normal;
            }
            Place(up, 1f);
            Place(down, 0f);
        }

        void Place(RectTransform arrow, float side)
        {
            arrow.gameObject.SetActive(!Locked);
            arrow.GetComponent<Image>().color = Kit.Selected;
            if (arrow.parent == texts[cursor].transform) return;
            arrow.SetParent(texts[cursor].transform, false);
            arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, side);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.anchoredPosition = Vector2.zero;
        }

        // También repinta si el juego cambia el tema o los colores de sus textos.
        void LateUpdate() => Refresh();

        public override void OnMove(AxisEventData e)
        {
            if (Locked) return;
            switch (e.moveDir)
            {
                case MoveDirection.Up: Step(1); break;
                case MoveDirection.Down: Step(-1); break;
                case MoveDirection.Left: MoveTo(cursor - 1); break;
                case MoveDirection.Right: MoveTo(cursor + 1); break;
            }
        }

        void Step(int delta)
        {
            int d = digits[cursor];
            // De la casilla vacía se pasa al 1 o al 9; después, del 9 al 0 y al revés.
            digits[cursor] = d == Empty ? (delta > 0 ? 1 : 9) : (d + delta + 10) % 10;
            sent = false;
            AudioController.Play("click_next_prev");
        }

        void MoveTo(int index)
        {
            if (index < 0 || index >= digits.Length) return;
            cursor = index;
            sent = false; // se va a corregir, no a empezar de nuevo
            AudioController.Play("click_natural");
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (Locked) return;
            AudioController.Play("click_next_prev");
            int empty = FirstEmpty;
            if (empty >= 0) cursor = empty; // aún falta alguna cifra
            else Send();
        }

        void Update()
        {
            if (Locked || !Input.anyKeyDown) return;
            foreach (char c in Input.inputString)
            {
                if (c == '\b')
                {
                    sent = false;
                    if (digits[cursor] == Empty && cursor > 0) cursor--;
                    digits[cursor] = Empty;
                }
                else if (c >= '0' && c <= '9')
                {
                    if (sent) Clear();
                    digits[cursor] = c - '0';
                    AudioController.Play("click_next_prev");
                    if (cursor < digits.Length - 1) cursor++;
                    else if (FirstEmpty < 0) { Send(); return; }
                    else cursor = FirstEmpty;
                }
            }
        }
    }
}
