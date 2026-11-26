using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Raíces del árbol de UI Toolkit. Se usan los UIDocument activos (y el árbol del panel
    /// como respaldo) para recorrer la pantalla actual sin depender de referencias del juego.
    /// </summary>
    internal static class UiTree
    {
        public static IEnumerable<VisualElement> GatherRoots()
        {
            var result = new List<VisualElement>();
            var seen = new HashSet<IntPtr>();

            void Add(VisualElement? element)
            {
                if (element == null) return;
                try
                {
                    if (!seen.Add(element.Pointer)) return;
                }
                catch { return; }
                result.Add(element);
            }

            UIDocument[]? docs = null;
            try { docs = UnityEngine.Object.FindObjectsOfType<UIDocument>(); } catch { }
            if (docs == null) return result;

            foreach (var doc in docs)
            {
                VisualElement? root = null;
                try { root = doc.rootVisualElement; } catch { }
                Add(root);

                try
                {
                    var panel = root?.panel;
                    if (panel != null) Add(panel.visualTree);
                }
                catch { }
            }

            return result;
        }
    }
}
