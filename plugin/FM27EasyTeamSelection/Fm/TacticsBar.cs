using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine.UIElements;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>
    /// Adds three buttons to the Tactics screen bar, next to "Quick Pick":
    ///
    ///   [ First 11 ] [ Second 11 ] [ Complete Squad ]
    ///
    /// They are plain UI Toolkit buttons that copy the USS classes of the real "Quick Pick"
    /// button, so they inherit the installed skin without touching any bundle.
    /// </summary>
    internal static class TacticsBar
    {
        private const string NamePrefix = "fm27ets-tactics-";
        private const int CheckEveryFrames = 45;
        private const int MaxSearchDepth = 70;

        private static readonly string[] DefaultLabels =
        {
            "quick pick", "eleccion rapida", "seleccion rapida", "accion rapida", "pickoptions",
        };

        private static ManualLogSource? _log;
        private static bool _enabled;
        private static string[] _labels = DefaultLabels;

        private static readonly List<Button> Buttons = new List<Button>();
        private static VisualElement? _host;
        private static int _frame;
        private static int _misses;
        private static bool _warnedMissing;
        private static bool _sawTick;

        public static void Configure(ManualLogSource log, bool enabled, string anchorLabels)
        {
            _log = log;
            _enabled = enabled;

            var parts = new List<string>();
            foreach (var raw in (anchorLabels ?? "").Split(','))
            {
                var label = Ui.Normalise(raw);
                if (label.Length > 0) parts.Add(label);
            }
            if (parts.Count > 0) _labels = parts.ToArray();
        }

        public static void Tick()
        {
            // Proof that the frame hook is wired: without it nothing else in this class runs.
            if (!_sawTick)
            {
                _sawTick = true;
                _log?.LogInfo("[Tactics] tick hook alive (enabled=" + _enabled + ")");
            }

            if (!_enabled) return;
            if (++_frame % CheckEveryFrames != 0) return;

            try
            {
                if (!Attached()) Rebuild();
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Tactics] " + e.GetType().Name + ": " + e.Message);
            }
        }

        // ---------- creation ----------

        private static bool Attached()
        {
            if (Buttons.Count != 3 || _host == null) return false;

            try
            {
                if (_host.panel == null) return false;
            }
            catch { return false; }

            foreach (var button in Buttons)
            {
                try
                {
                    if (button == null || button.panel == null) return false;
                    var parent = button.parent;
                    if (parent == null || parent.Pointer != _host.Pointer) return false;
                }
                catch { return false; }
            }
            return true;
        }

        private static void Rebuild()
        {
            Buttons.Clear();
            _host = null;

            if (!FindAnchor(out var parent, out var index, out var anchor))
            {
                if (++_misses >= 1 && !_warnedMissing)
                {
                    _warnedMissing = true;
                    _log?.LogInfo("[Tactics] no Quick Pick button on this screen " +
                                  "(expected outside Tactics). Labels: " + string.Join(" | ", _labels));
                }
                return;
            }

            _misses = 0;
            _warnedMissing = false;

            // New screen: the previous SpeakTo target is no longer valid.
            Selection.Invalidate();
            RemoveOld(parent);

            var source = Ui.StyleSource(parent, anchor);
            var created = new List<Button>(3)
            {
                CreateButton(source, "First 11", () => LoadSelection(0)),
                CreateButton(source, "Second 11", () => LoadSelection(1)),
                CreateButton(source, "Complete Squad", CompleteSquad),
            };

            for (var i = 0; i < created.Count; i++)
            {
                try
                {
                    parent.Insert(index + i, created[i]);
                }
                catch (Exception e)
                {
                    _log?.LogWarning("[Tactics] could not insert button: " + e.GetType().Name + ": " + e.Message);
                    return;
                }
            }

            Buttons.AddRange(created);
            _host = parent;
            StyleEdges();

            _log?.LogInfo($"[Tactics] 3 buttons inserted (index {index}, style from " +
                          (source == null ? "<none>" : Ui.Classes(source) + ")"));
        }

        private static void RemoveOld(VisualElement parent)
        {
            try
            {
                for (var i = parent.childCount - 1; i >= 0; i--)
                {
                    VisualElement child;
                    try { child = parent.ElementAt(i); } catch { break; }
                    if (child == null) continue;

                    var name = "";
                    try { name = child.name ?? ""; } catch { }
                    if (name.StartsWith(NamePrefix, StringComparison.Ordinal)) parent.Remove(child);
                }
            }
            catch { }
        }

        private static bool FindAnchor(out VisualElement parent, out int index, out VisualElement anchor)
        {
            parent = null!;
            index = -1;
            anchor = null!;

            foreach (var root in Ui.Roots())
            {
                var search = new AnchorSearch();
                Walk(root, 0, search);
                if (search.Found == null) continue;

                parent = search.Parent!;
                index = search.Index;
                anchor = search.Found;
                return true;
            }
            return false;
        }

        private sealed class AnchorSearch
        {
            public VisualElement? Found;
            public VisualElement? Parent;
            public int Index = -1;
        }

        private static void Walk(VisualElement element, int depth, AnchorSearch search)
        {
            if (search.Found != null || depth > MaxSearchDepth) return;

            try
            {
                var name = element.name ?? "";
                if (name.StartsWith(NamePrefix, StringComparison.Ordinal)) return;

                if (Matches(Ui.TextOf(element)) || Matches(name))
                {
                    // Only useful if we also know where to insert (the bar row).
                    if (Ui.TryFindSlot(element, out var parent, out var index))
                    {
                        search.Found = element;
                        search.Parent = parent;
                        search.Index = index;
                        return;
                    }
                }
            }
            catch { return; }

            var count = Ui.ChildCount(element);
            for (var i = 0; i < count && i < 400; i++)
            {
                VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child != null) Walk(child, depth + 1, search);
            }
        }

        private static bool Matches(string? text)
        {
            var value = Ui.Normalise(text);
            if (value.Length == 0) return false;

            var compact = value.Replace(" ", "");
            foreach (var label in _labels)
            {
                if (value.IndexOf(label, StringComparison.Ordinal) >= 0) return true;

                var labelCompact = label.Replace(" ", "");
                if (labelCompact.Length >= 6 &&
                    compact.IndexOf(labelCompact, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static Button CreateButton(Button? source, string text, Action onClick)
        {
            var button = new Button();
            try { button.text = text; } catch { }
            try { button.name = NamePrefix + text.ToLowerInvariant().Replace(' ', '-'); } catch { }

            // Same classes as the real button, so the skin applies.
            try
            {
                if (source != null)
                {
                    var classes = source.GetClassesForIteration();
                    var count = classes?.Count ?? 0;
                    for (var i = 0; i < count; i++)
                    {
                        var cls = classes![i];
                        if (string.IsNullOrEmpty(cls) || cls == Button.ussClassName) continue;
                        button.AddToClassList(cls);
                    }
                }
            }
            catch { }

            try
            {
                var style = button.style;
                style.marginLeft = 0f;
                style.marginRight = 0f;
                style.flexGrow = 0f;
                style.flexShrink = 0f;
                style.borderTopLeftRadius = 0f;
                style.borderTopRightRadius = 0f;
                style.borderBottomLeftRadius = 0f;
                style.borderBottomRightRadius = 0f;
            }
            catch { }

            Attach(button, onClick);
            return button;
        }

        private static void Attach(Button button, Action handler)
        {
            try
            {
                button.clickable.clicked =
                    Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(handler);
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Tactics] could not wire the click: " + e.GetType().Name + ": " + e.Message);
            }
        }

        /// <summary>Glued to each other, with breathing room on both ends.</summary>
        private static void StyleEdges()
        {
            for (var i = 0; i < Buttons.Count; i++)
            {
                try
                {
                    var style = Buttons[i].style;
                    style.alignSelf = Align.Center;
                    style.marginLeft = i == 0 ? 12f : 0f;
                    style.marginRight = i == Buttons.Count - 1 ? 14f : 0f;
                }
                catch { }
            }
        }

        // ---------- actions ----------

        private static void LoadSelection(int index)
        {
            var letter = ((char)('A' + index)).ToString();
            try
            {
                if (Selection.Load(index))
                {
                    _log?.LogInfo($"[Tactics] selection {letter} loaded");
                    return;
                }
                _log?.LogWarning($"[Tactics] could not load selection {letter}; try again in a second");
            }
            catch (Exception e)
            {
                _log?.LogError($"[Tactics] selection {letter}: {e.GetType().Name}: {e.Message}");
            }
        }

        private static void CompleteSquad()
        {
            try
            {
                var payload = SI.Core.TypedValue.Create(true);

                if (Interop.Send("EventFmxQuickPickUnpickedOnly", payload))
                {
                    _log?.LogInfo("[Tactics] Complete Squad: empty slots filled");
                    return;
                }

                if (Selection.SendToPanel("EventFmxQuickPickUnpickedOnly", payload))
                {
                    _log?.LogInfo("[Tactics] Complete Squad: empty slots filled (SpeakTo target)");
                    return;
                }

                _log?.LogWarning("[Tactics] Complete Squad: no target available; try again in a second");
            }
            catch (Exception e)
            {
                _log?.LogError("[Tactics] Complete Squad: " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
