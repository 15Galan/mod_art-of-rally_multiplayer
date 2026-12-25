using I2.Loc;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Datos del coche del garaje del juego (bandera, motor, aspiración, transmisión,
    /// cuentakilómetros, eventos y podios), sin la descripción.
    /// </summary>
    internal sealed class KitCarSpecs
    {
        GameObject root;
        Image flag;
        Text engine, aspiration, transmission, odometer, events, podiums;

        internal const float Height = 345f;

        /// <summary>Crea el bloque; valueX es el centro de la columna de valores (como en los selectores).</summary>
        internal static KitCarSpecs Create(Transform parent, float width, float valueX)
        {
            var k = new KitCarSpecs();
            var holder = KitScreen.Section(parent, "Datos del coche", width, Height, false);
            Object.DestroyImmediate(holder.GetComponent<VerticalLayoutGroup>());
            var go = Kit.Clone(Kit.SpecsTemplate, holder, "Specs");
            var history = go.transform.Find("History");
            if (history) Object.DestroyImmediate(history.gameObject);
            // En el juego la bandera queda 240 por encima del centro del bloque: arriba del todo.
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -240f);
            k.root = holder.gameObject;
            k.flag = go.transform.Find("CountryImage")?.GetComponent<Image>();
            k.engine = k.Value(go, "Engine", valueX);
            k.aspiration = k.Value(go, "Aspiration", valueX);
            k.transmission = k.Value(go, "Transmission", valueX);
            k.odometer = k.Value(go, "Odometer", valueX);
            k.events = k.Value(go, "Events", valueX);
            k.podiums = k.Value(go, "Podiums", valueX);
            return k;
        }

        Text Value(GameObject go, string row, float valueX)
        {
            var t = go.transform.Find("PerformanceAndStats/" + row + "/Value")?.GetComponent<Text>();
            if (!t) return null;
            var rt = t.rectTransform;
            rt.anchoredPosition = new Vector2(valueX, rt.anchoredPosition.y);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        /// <summary>Muestra los datos de un coche; null (o bloqueado) oculta el bloque.</summary>
        internal void Show(Car car)
        {
            if (!root) return;
            bool visible = car != null && car.carStats != null && car.carStats.IsUnlocked;
            root.SetActive(visible);
            if (!visible) return;
            var s = car.carStats;
            try
            {
                Set(engine, s.Engine.ToString().ToLower());
                Set(aspiration, s.GetAspirationStringLocalized().ToLower());
                Set(transmission, s.Gears + " " + ScriptLocalization.speed.ToLower() + " " + s.Transmission.ToString().ToLower());
                var platform = Platform.Get();
                float km = platform.GetIntStat(s.StatsOdometer) / 1000f;
                Set(odometer, SaveGame.GetInt("SETTINGS_SPEED_UNITS") == 0
                    ? MathUtilities.ConvertKilometresToMiles(km).ToString("n0") + " " + ScriptLocalization.miles
                    : km.ToString("n0") + " km");
                Set(events, platform.GetIntStat(s.StatsEvents).ToString());
                Set(podiums, platform.GetIntStat(s.StatsPodiums).ToString());
                string code = CountryCode(s.Country);
                if (flag) flag.sprite = code != null ? Resources.Load<Sprite>("Sprites/CountryFlags/" + code) : null;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Datos del coche: " + e.Message); }
        }

        static void Set(Text t, string s) { if (t) t.text = s; }

        static string CountryCode(CarSpecs.Country c)
        {
            switch (c)
            {
                case CarSpecs.Country.FRANCE: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_France);
                case CarSpecs.Country.ITALY: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Italy);
                case CarSpecs.Country.AMERICA: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_United_States);
                case CarSpecs.Country.GERMANY: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Germany);
                case CarSpecs.Country.RUSSIA: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Russian_Federation);
                case CarSpecs.Country.ENGLAND: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_United_Kingdom);
                case CarSpecs.Country.SWEDEN: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Sweden);
                case CarSpecs.Country.JAPAN: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Japan);
                case CarSpecs.Country.CZECH_REPUBLIC: return CountryCodes.GetValueFromKey(ScriptLocalization.Country_Czech_Republic);
            }
            return null;
        }
    }
}
