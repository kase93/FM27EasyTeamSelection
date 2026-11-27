using System;
using System.Collections.Generic;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>
    /// Reading of the <c>SI.Bindable.Bindings</c> tree, only to resolve the
    /// <c>SpeakTo</c> target of the Tactics screen.
    ///
    /// Rules learned the hard way from crashes: touching an old instance or walking the tree
    /// while the core releases it causes <c>AccessViolation</c>. That is why only
    /// instances seen in the last frames are used, in a single pass and with a node budget.
    /// </summary>
    internal static class BindingTree
    {
        private const int FreshFrames = 90;
        private const int MaxDepth = 12;
        private const int MaxNodes = 12000;
        private const int MaxSiblings = 500;

        private struct SeenInstance
        {
            public SI.Bindable.Bindings Instance;
            public int Frame;
        }

        private static readonly Dictionary<IntPtr, SeenInstance> Instances =
            new Dictionary<IntPtr, SeenInstance>();

        /// <summary>Called from the postfixes of <c>Bindings.Update</c> and <c>get_RootNode</c>.</summary>
        public static void Seen(SI.Bindable.Bindings? bindings)
        {
            if (bindings == null) return;
            try
            {
                Instances[bindings.Pointer] = new SeenInstance
                {
                    Instance = bindings,
                    Frame = UnityEngine.Time.frameCount,
                };
            }
            catch { }
        }

        /// <summary>First node with that name (case-insensitive) and a non-null value.</summary>
        public static bool TryFindValue(string wanted, out SI.Core.TypedValue? value)
        {
            value = null;
            var now = UnityEngine.Time.frameCount;

            foreach (var pair in Instances)
            {
                if (now - pair.Value.Frame > FreshFrames) continue;

                SI.Bindable.Bindings.Node? root = null;
                try { root = pair.Value.Instance.m_root; } catch { }
                if (root == null) continue;

                var visited = 0;
                try
                {
                    if (Find(root, wanted, 0, ref visited, ref value)) return true;
                }
                catch
                {
                    value = null;
                }
            }
            return false;
        }

        private static bool Find(
            SI.Bindable.Bindings.Node node,
            string wanted,
            int depth,
            ref int visited,
            ref SI.Core.TypedValue? value)
        {
            if (depth > MaxDepth || visited > MaxNodes) return false;
            visited++;

            string name;
            try { name = node.m_name ?? ""; } catch { return false; }

            if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase))
            {
                SI.Core.TypedValue? candidate = null;
                try { candidate = node.Value; } catch { }
                if (candidate != null)
                {
                    var isNull = true;
                    try { isNull = candidate.IsNull; } catch { }
                    if (!isNull)
                    {
                        value = candidate;
                        return true;
                    }
                }
            }

            var cursor = Child(node);
            var guard = 0;
            while (cursor != null && guard++ < MaxSiblings && visited <= MaxNodes)
            {
                if (Find(cursor, wanted, depth + 1, ref visited, ref value)) return true;
                cursor = Sibling(cursor);
            }
            return false;
        }

        private static SI.Bindable.Bindings.Node? Child(SI.Bindable.Bindings.Node node)
        {
            try { return node.m_firstChild; } catch { return null; }
        }

        private static SI.Bindable.Bindings.Node? Sibling(SI.Bindable.Bindings.Node node)
        {
            try { return node.m_nextSibling; } catch { return null; }
        }
    }
}
