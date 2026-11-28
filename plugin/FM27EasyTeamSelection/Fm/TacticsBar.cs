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
        private const float ButtonPadding = 9f;
        private const float MinButtonWidth = 40f;

        /// <summary>Fallback corner radius when the source button reports none (the game's tabs use 4).</summary>
        private const float DefaultRadius = 4f;
        private const int FastCheckEveryFrames = 10;
        private const int MaxPendingPasses = 12;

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
        private static string _fitLog = "";
        private static readonly float[] LastWidths = new float[3];
        private static readonly Dictionary<string, float[]> GoodWidths = new Dictionary<string, float[]>();
        private static float[] _slotWidths = new float[3];
        private static string _goodKey = "";
        private static bool _pendingFit;
        private static int _pendingPasses;

        // Pinned once, on the first screen that has a good style source: the bar must not change
        // size between Tactics and Review Team Selection, and those screens offer different buttons.
        private static string[]? _pinnedClasses;
        private static float _pinnedRadius = DefaultRadius;
        private static int _pinnedScore = int.MinValue;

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

            // Fast polling while the bar is being sized, or while we are still looking for
            // the anchor: otherwise the bar shows up a second late, or shows up at the old size
            // first. Steady state stays at the slow interval (the walk is not free).
            var frame = ++_frame;
            var interval = _pendingFit || (_misses > 0 && _misses < 30)
                ? FastCheckEveryFrames
                : CheckEveryFrames;
            if (frame % interval != 0) return;

            try
            {
                if (!Attached()) Rebuild();
                else FitAll();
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
            // Detach the previous bar first: Ui.TryFindSlot counts children and finds the insert
            // index, and our own three buttons inflate both. Detaching after that shifted the bar
            // by up to three slots.
            DetachOld();
            Buttons.Clear();
            _host = null;
            _fitLog = "";
            Array.Clear(LastWidths, 0, 3);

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

            var source = Ui.StyleSource(parent, anchor, out var styleScore);

            // Pin the first source so both screens look identical, but take a better one if a later
            // screen offers it: without a pin the bar changed size between screens, without the
            // upgrade it could stay locked to the smaller combo look.
            if (source != null && styleScore >= _pinnedScore)
            {
                var picked = Ui.ClassList(source);
                if (picked.Count > 0)
                {
                    _pinnedClasses = picked.ToArray();
                    _pinnedRadius = RadiusOf(source);
                    _pinnedScore = styleScore;
                }
            }

            var classes = _pinnedClasses ?? Array.Empty<string>();
            var key = string.Join(" ", classes);

            // Known widths (same skin source, second build) mean the bar can be shown at once;
            // on a first run it stays invisible until the labels have been measured, so it never
            // flashes at the skin's default size while the screen loads.
            _goodKey = key;
            _pendingFit = !GoodWidths.TryGetValue(_goodKey, out var cached) || cached == null;
            _slotWidths = _pendingFit ? new float[3] : (float[])cached!.Clone();
            _pendingPasses = 0;

            var created = new List<Button>(3)
            {
                CreateButton(classes, _pinnedRadius, "First 11", 0, () => LoadSelection(0)),
                CreateButton(classes, _pinnedRadius, "Second 11", 1, () => LoadSelection(1)),
                CreateButton(classes, _pinnedRadius, "Complete Squad", 2, CompleteSquad),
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
                    foreach (var orphan in created)
                    {
                        try { orphan.RemoveFromHierarchy(); } catch { }
                    }
                    return;
                }
            }

            Buttons.AddRange(created);
            _host = parent;
            StyleEdges();
            FitAll();

            _log?.LogInfo($"[Tactics] 3 buttons inserted (index {index}, style from " +
                          (classes.Length == 0 ? "<none>" : key) + ")");
        }

        /// <summary>Removes the buttons this plugin added, by reference: the name can fail to set.</summary>
        private static void DetachOld()
        {
            foreach (var button in Buttons)
            {
                try { if (button != null) button.RemoveFromHierarchy(); } catch { }
            }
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

        private static Button CreateButton(string[] classes, float radius, string text, int slot, Action onClick)
        {
            var button = new Button();
            try { button.text = text; } catch { }
            try { button.name = NamePrefix + text.ToLowerInvariant().Replace(' ', '-'); } catch { }

            // Same classes as the real button, so the skin applies.
            for (var i = 0; i < classes.Length; i++)
            {
                var cls = classes[i];
                if (string.IsNullOrEmpty(cls) || cls == Button.ussClassName) continue;
                try { button.AddToClassList(cls); } catch { }
            }

            try
            {
                var style = button.style;
                style.marginLeft = 0f;
                style.marginRight = 0f;
                style.flexGrow = 0f;
                style.flexShrink = 0f;
                // One segmented group: only the outer corners are rounded (left of the first button,
                // right of the last), inner corners stay square so the three read as one control.
                style.borderTopLeftRadius = slot == 0 ? radius : 0f;
                style.borderBottomLeftRadius = slot == 0 ? radius : 0f;
                style.borderTopRightRadius = slot == 2 ? radius : 0f;
                style.borderBottomRightRadius = slot == 2 ? radius : 0f;
                // The copied skin class may pin a width meant for a one-word segment
                // ("All Matches", "Next Match"); never wrap or clip our longer labels.
                style.whiteSpace = WhiteSpace.NoWrap;
                style.width = new StyleLength(StyleKeyword.Auto);
                style.paddingLeft = ButtonPadding;
                style.paddingRight = ButtonPadding;
                // Two 1px borders meet on the inner seams; keep only the right one so the group
                // shows single 1px lines instead of a doubled 2px seam.
                if (slot > 0) style.borderLeftWidth = 0f;

                var cached = _slotWidths[slot];
                if (cached > 0f)
                {
                    style.minWidth = cached;
                    style.opacity = 1f;
                }
                else
                {
                    style.minWidth = MinButtonWidth;
                    style.opacity = 0f;
                }
            }
            catch { }

            Attach(button, onClick);
            return button;
        }

        /// <summary>Corner radius of the source button: the game's tab pills are rounded, not square.</summary>
        private static float RadiusOf(Button? source)
        {
            if (source != null)
            {
                try
                {
                    var value = source.resolvedStyle.borderTopLeftRadius;
                    if (value > 0f) return value;
                }
                catch { }
            }
            return DefaultRadius;
        }

        // ---------- sizing ----------

        /// <summary>
        /// Makes every button wide enough for its full label. The style copied from the game
        /// button can carry a fixed width (that is why the bar collapsed to ~24px segments on
        /// the Review Team Selection screen), so the real text width is measured and enforced as
        /// <c>min-width</c>; inline styles win over the USS class.
        /// </summary>
        private static void FitAll()
        {
            if (Buttons.Count != 3) return;

            var widths = new float[3];
            var measured = true;
            var stable = true;

            for (var i = 0; i < 3; i++)
            {
                var button = Buttons[i];
                var width = button == null ? 0f : Fit(button);
                widths[i] = width;

                if (width <= 0f)
                {
                    measured = false;
                    continue;
                }
                if (!Settled(i, width)) stable = false;
            }

            if (_pendingFit)
            {
                if ((!measured || !stable) && ++_pendingPasses < MaxPendingPasses) return;
                Show();
            }

            if (measured)
            {
                Array.Copy(widths, _slotWidths, 3);
                // Clone: the dictionary must not alias the array that the next pass overwrites.
                GoodWidths[_goodKey] = (float[])_slotWidths.Clone();
            }

            var signature = widths[0].ToString("0.#") + "/" + widths[1].ToString("0.#") +
                            "/" + widths[2].ToString("0.#");
            if (signature == _fitLog || widths[0] <= 0f) return;
            _fitLog = signature;
            _log?.LogInfo("[Tactics] label widths fitted: " + signature + " px");
        }

        /// <summary>True once the width matched the previous pass (font resolved).</summary>
        private static bool Settled(int slot, float width)
        {
            var last = LastWidths[slot];
            LastWidths[slot] = width;
            return last > 0f && Math.Abs(last - width) <= 0.5f;
        }

        private static void Show()
        {
            _pendingFit = false;
            _pendingPasses = 0;
            for (var i = 0; i < Buttons.Count; i++)
            {
                try { if (Buttons[i] != null) Buttons[i].style.opacity = 1f; } catch { }
            }
        }

        /// <summary>Sets <c>min-width</c> from the measured text; returns the width used.</summary>
        private static float Fit(Button button)
        {
            string text;
            try { text = button.text ?? ""; } catch { return 0f; }
            if (text.Length == 0) return 0f;

            var width = TextWidth(button, text);
            if (width <= 0f) return 0f;

            var wanted = Math.Max(MinButtonWidth, width + ButtonPadding * 2f);
            try
            {
                var style = button.style;
                style.whiteSpace = WhiteSpace.NoWrap;
                style.flexShrink = 0f;
                style.flexGrow = 0f;
                style.minWidth = wanted;
            }
            catch { }

            return wanted;
        }

        private static float TextWidth(Button button, string text)
        {
            try
            {
                var size = button.MeasureTextSize(
                    text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                if (size.x > 1f) return size.x;
            }
            catch { }

            // Measurement unavailable (no panel yet): report nothing, so the pass is not counted
            // as settled and the bar keeps its opacity until a real measurement arrives.
            return 0f;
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
