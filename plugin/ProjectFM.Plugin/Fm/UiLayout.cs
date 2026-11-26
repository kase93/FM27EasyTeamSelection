using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Dónde colocar un botón propio dentro de la UI del juego.
    ///
    /// En FM27 los controles son compuestos: la etiqueta "Quick Pick" vive dentro de un
    /// contenedor que a su vez está en una fila. Subir "hasta el primer ancestro" acaba en
    /// bandas de ancho completo (fue el fallo de la primera versión). La regla aquí es:
    /// buscar la **fila de la barra** (clase `justify-content-end` o `row-direction` con varios
    /// hijos) e insertar antes del hijo que contiene el ancla, no dentro de él.
    /// </summary>
    internal static class UiLayout
    {
        /// <summary>Punto de inserción: padre + índice, junto al ancla.</summary>
        public static bool TryFindSlot(
            VisualElement match,
            out VisualElement parent,
            out int index,
            out string reason)
        {
            parent = null!;
            index = -1;
            reason = "sin fila";

            var path = new List<VisualElement>();
            var cursor = match;
            for (var i = 0; i < 8 && cursor != null; i++)
            {
                path.Add(cursor);
                try { cursor = cursor.parent; } catch { break; }
            }
            if (path.Count < 2) return false;

            // 1) barra alineada a la derecha: la de Quick Pick / Advice / Undo
            for (var i = 1; i < path.Count; i++)
            {
                var candidate = path[i];
                var classes = Texts.Classes(candidate);
                if (classes.IndexOf("justify-content-end", StringComparison.Ordinal) < 0) continue;
                if (ChildCount(candidate) < 2) continue;
                parent = candidate;
                index = IndexOf(candidate, path[i - 1]);
                reason = "fila justify-content-end";
                return index >= 0;
            }

            // 2) cualquier fila horizontal con varios hijos
            for (var i = 1; i < path.Count; i++)
            {
                var candidate = path[i];
                var classes = Texts.Classes(candidate);
                if (classes.IndexOf("row-direction", StringComparison.Ordinal) < 0) continue;
                if (ChildCount(candidate) < 3) continue;
                parent = candidate;
                index = IndexOf(candidate, path[i - 1]);
                reason = "fila row-direction";
                return index >= 0;
            }

            // 3) último recurso: el padre directo
            var direct = Parent(match);
            if (direct == null) return false;
            parent = direct;
            index = IndexOf(direct, match);
            reason = "padre directo";
            return index >= 0;
        }

        /// <summary>Botón del que copiar el estilo (el primero de la fila destino).</summary>
        public static Button? StyleSource(VisualElement parent, VisualElement? exclude)
        {
            var count = ChildCount(parent);
            for (var i = 0; i < count && i < 40; i++)
            {
                VisualElement child;
                try { child = parent.ElementAt(i); } catch { break; }
                if (child == null || (exclude != null && child.Pointer == exclude.Pointer)) continue;

                var button = child.TryCast<Button>();
                if (button != null) return button;

                if (ChildCount(child) == 0) continue;
                VisualElement grand;
                try { grand = child.ElementAt(0); } catch { continue; }
                var inner = grand?.TryCast<Button>();
                if (inner != null) return inner;
            }
            return null;
        }

        public static int ChildCount(VisualElement element)
        {
            try { return element.childCount; } catch { return 0; }
        }

        public static VisualElement? Parent(VisualElement element)
        {
            try { return element.parent; } catch { return null; }
        }

        public static int IndexOf(VisualElement parent, VisualElement child)
        {
            try { return parent.IndexOf(child); } catch { return -1; }
        }

        public static bool IsAlive(VisualElement? element)
        {
            if (element == null) return false;
            try { return element.panel != null; } catch { return false; }
        }
    }
}
