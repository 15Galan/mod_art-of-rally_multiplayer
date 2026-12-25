using UnityEngine;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Tarjeta del tramo del menú de contrarreloj (silueta del recorrido, firme y distancia).
    /// Conserva el DisplayStageInfo del juego, que solo pinta la tarjeta.
    /// </summary>
    internal sealed class KitStageCard
    {
        GameObject root;
        DisplayStageInfo info;

        internal GameObject Root => root;

        internal static KitStageCard Create(Transform parent)
        {
            var card = new KitStageCard();
            card.root = Kit.Clone(Kit.StageCardTemplate, parent, "Tarjeta del tramo", typeof(DisplayStageInfo));
            card.info = card.root.GetComponent<DisplayStageInfo>();
            return card;
        }

        /// <summary>Muestra un tramo; null la oculta (p. ej. tramo aleatorio).</summary>
        internal void Show(Stage stage)
        {
            if (!root) return;
            root.SetActive(stage != null && info);
            if (stage != null && info) info.UpdateStageInfo(stage);
        }
    }
}
