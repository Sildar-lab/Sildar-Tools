using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // A small two-thumb slider for the On and Off number of a material property: [Off field] -slider- [On field].
    // The track runs from the low limit on the left (0) to the high limit on the right (1 or 100).
    // The thumbs can cross (an inverted toggle has On smaller than Off). The limits start as the range of the
    // property (or 0 to 1) and grow when a value outside them is typed, so a thumb never gets stuck at an end.
    // The slider never writes data: it reports changes through the callbacks and the caller stores them.
    internal class ToggleTweakValueSlider : VisualElement
    {
        // Compact: at least 30 px. It asks for 40 px and takes all the free room of the row.
        internal const float MinWidth = 30f;
        internal const float BasisWidth = 40f;
        // Below this width the track is hidden (the row never overflows because of the slider).
        private const float HideBelow = 30f;
        private const float ThumbSize = 12f;
        private const float Pad = ThumbSize / 2f;

        // Grey thumbs and field lines; only the span between them is blue. On is a solid dot, Off a ring.
        // Properties, not static readonly copies: theme colors may not be read while Unity creates a window (ui-refresh P1).
        internal static Color OnColor => ToggleTweakStyle.LightGrey;
        internal static Color OffColor => ToggleTweakStyle.LightGrey;
        internal static Color FieldLineColor => ToggleTweakStyle.Grey;

        // Called at the first change of a drag, for every change (isOn, value), and when the drag ends.
        internal Action onBegin;
        internal Action<bool, float> onChanged;
        internal Action onEnd;

        private readonly VisualElement lane;
        private readonly VisualElement span;
        private readonly VisualElement thumbOn;
        private readonly VisualElement thumbOff;
        private float limitMin;
        private float limitMax;
        private float onValue;
        private float offValue;
        private bool dragging;
        private bool began;
        private bool dragIsOn;
        private bool lastGrabbedOn;
        private float grabOffset;

        internal ToggleTweakValueSlider(float min, float max, float on, float off)
        {
            limitMin = min;
            limitMax = max;
            style.height = 18;
            // Starts small (so the row does not wrap because of it) and grows into all free room of the row (no largest width).
            style.flexBasis = BasisWidth;
            style.minWidth = MinWidth;
            style.flexGrow = 1;
            style.flexShrink = 1;
            style.marginLeft = 2;
            style.marginRight = 2;

            lane = new VisualElement();
            lane.pickingMode = PickingMode.Ignore;
            lane.style.position = Position.Absolute;
            lane.style.left = Pad;
            lane.style.right = Pad;
            lane.style.top = 0;
            lane.style.bottom = 0;
            Add(lane);

            var line = new VisualElement();
            line.pickingMode = PickingMode.Ignore;
            line.style.position = Position.Absolute;
            line.style.left = 0;
            line.style.right = 0;
            line.style.top = 8;
            line.style.height = 2;
            line.style.backgroundColor = ToggleTweakStyle.SliderTrack;
            ToggleTweakStyle.Round(line, 1);
            lane.Add(line);

            span = new VisualElement();
            span.pickingMode = PickingMode.Ignore;
            span.style.position = Position.Absolute;
            span.style.top = 8;
            span.style.height = 2;
            span.style.backgroundColor = new Color(ToggleTweakStyle.Blue.r, ToggleTweakStyle.Blue.g, ToggleTweakStyle.Blue.b, 0.6f);
            lane.Add(span);

            thumbOff = MakeThumb(false);
            thumbOn = MakeThumb(true);
            lane.Add(thumbOff);
            lane.Add(thumbOn);

            RegisterCallback<GeometryChangedEvent>(OnGeometry);
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(evt => EndDrag());

            SetValues(on, off);
        }

        // The On and Off fields and the slider in one inline block that stays in one piece. It grows with the
        // slider (never wider than its parts at full size) and never gets narrower than its parts at their smallest.
        // Call FitWidth again after adding children later.
        internal static VisualElement MakeGroup(params VisualElement[] children)
        {
            var group = new VisualElement();
            ToggleTweakUi.Row(group);
            ToggleTweakUi.Flex(group, 1, 1);
            foreach (VisualElement child in children)
                group.Add(child);
            FitWidth(group);
            return group;
        }

        // Sets the smallest and largest width of a group from its children (fixed widths, the slider's limits,
        // inner groups). A child with no known width leaves the largest width open.
        internal static void FitWidth(VisualElement group)
        {
            float min = 0f;
            float max = 0f;
            bool maxKnown = true;
            foreach (VisualElement c in group.Children())
            {
                float margins = Px(c.style.marginLeft) + Px(c.style.marginRight);
                if (c is ToggleTweakValueSlider)
                {
                    min += MinWidth + margins;
                    maxKnown = false; // the slider grows into all free room
                    continue;
                }
                float width = Px(c.style.width);
                float minW = Px(c.style.minWidth);
                float maxW = Px(c.style.maxWidth);
                min += Mathf.Max(minW, width) + margins;
                if (maxW > 0f)
                    max += maxW + margins;
                else if (width > 0f)
                    max += width + margins;
                else
                    maxKnown = false;
            }
            group.style.minWidth = min;
            // The row decides where to wrap from this size: ask only for the smallest width, then grow into free room.
            group.style.flexBasis = min;
            if (maxKnown && max > 0f)
                group.style.maxWidth = max;
            else
                group.style.maxWidth = StyleKeyword.Null;
        }

        // A set length in pixels, else 0.
        private static float Px(StyleLength length)
        {
            return length.keyword == StyleKeyword.Undefined && length.value.unit == LengthUnit.Pixel ? length.value.value : 0f;
        }

        // A thin grey line under each number field, so the two fields read as part of the slider.
        internal void TintFields(VisualElement onField, VisualElement offField)
        {
            Tint(onField, FieldLineColor);
            Tint(offField, FieldLineColor);
        }

        private static void Tint(VisualElement field, Color color)
        {
            VisualElement input = field != null ? field.Q(null, "unity-base-field__input") : null;
            if (input == null)
                return;
            input.style.borderBottomWidth = 2;
            input.style.borderBottomColor = color;
        }

        // The range of a Range property in the shaders of the renderer. Returns false (min and max unchanged)
        // when the property is not a Range property, or there is no renderer.
        internal static bool TryGetShaderRange(Renderer renderer, string property, ref float min, ref float max)
        {
            if (renderer == null || string.IsNullOrEmpty(property))
                return false;
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null)
                    continue;
                Shader shader = material.shader;
                int index = shader.FindPropertyIndex(property);
                if (index < 0)
                    continue;
                if (shader.GetPropertyType(index) != ShaderPropertyType.Range)
                    return false;
                Vector2 limits = shader.GetPropertyRangeLimits(index);
                if (limits.y <= limits.x)
                    return false;
                min = limits.x;
                max = limits.y;
                return true;
            }
            return false;
        }

        // Sets both values without calling the callbacks. A value outside the limits widens them.
        internal void SetValues(float on, float off)
        {
            onValue = on;
            offValue = off;
            Widen(on);
            Widen(off);
            Refresh();
        }

        private void Widen(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return;
            if (value < limitMin)
                limitMin = value;
            if (value > limitMax)
                limitMax = value;
            if (limitMax - limitMin < 0.0001f)
                limitMax = limitMin + 1f;
        }

        // Position of a value on the track, 0 to 1 (a thumb stays at the end for a NaN or infinite value).
        internal float ToFraction(float value)
        {
            if (float.IsNaN(value))
                return 0f;
            return Mathf.Clamp01((value - limitMin) / (limitMax - limitMin));
        }

        // The value at a track position (0 to 1): the end values are exact, the rest snaps to 0.01 (0.001 on a tiny range).
        internal float FromFraction(float fraction)
        {
            if (fraction <= 0f)
                return limitMin;
            if (fraction >= 1f)
                return limitMax;
            float value = limitMin + fraction * (limitMax - limitMin);
            float step = limitMax - limitMin < 0.5f ? 0.001f : 0.01f;
            return Mathf.Clamp(Mathf.Round(value / step) * step, limitMin, limitMax);
        }

        private VisualElement MakeThumb(bool isOn)
        {
            var thumb = new VisualElement();
            thumb.pickingMode = PickingMode.Ignore;
            thumb.tooltip = isOn
                ? "On value (solid dot, field on the right): drag it, or type the number. The thumbs can cross."
                : "Off value (ring, field on the left): drag it, or type the number. The thumbs can cross.";
            thumb.style.position = Position.Absolute;
            thumb.style.top = 3;
            ToggleTweakUi.Size(thumb, ThumbSize, ThumbSize);
            thumb.style.marginLeft = -Pad;
            ToggleTweakStyle.Round(thumb, Pad);
            Color color = isOn ? OnColor : OffColor;
            // On is a solid dot, Off is a ring: they stay apart when they are close or on the same spot.
            thumb.style.backgroundColor = isOn ? color : new Color(0.16f, 0.16f, 0.16f);
            thumb.style.borderTopWidth = 2;
            thumb.style.borderBottomWidth = 2;
            thumb.style.borderLeftWidth = 2;
            thumb.style.borderRightWidth = 2;
            thumb.style.borderTopColor = color;
            thumb.style.borderBottomColor = color;
            thumb.style.borderLeftColor = color;
            thumb.style.borderRightColor = color;
            return thumb;
        }

        private void Refresh()
        {
            float on = ToFraction(onValue);
            float off = ToFraction(offValue);
            thumbOn.style.left = new Length(on * 100f, LengthUnit.Percent);
            thumbOff.style.left = new Length(off * 100f, LengthUnit.Percent);
            span.style.left = new Length(Mathf.Min(on, off) * 100f, LengthUnit.Percent);
            span.style.width = new Length(Mathf.Abs(on - off) * 100f, LengthUnit.Percent);
        }

        private void OnGeometry(GeometryChangedEvent evt)
        {
            if (float.IsNaN(evt.newRect.width))
                return;
            lane.style.display = evt.newRect.width < HideBelow ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // ------------------------------------------------------------------ pointer

        private float LaneX(Vector3 worldPosition)
        {
            return lane.WorldToLocal(worldPosition).x;
        }

        private void OnDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || lane.resolvedStyle.display == DisplayStyle.None)
                return;
            float width = lane.layout.width;
            if (float.IsNaN(width) || width <= 0f)
                return;
            float x = LaneX(evt.position);
            float onX = ToFraction(onValue) * width;
            float offX = ToFraction(offValue) * width;
            float onDistance = Mathf.Abs(x - onX);
            float offDistance = Mathf.Abs(x - offX);
            // The nearest thumb; two thumbs on the same spot are taken in turns, so both can be reached.
            if (Mathf.Approximately(onDistance, offDistance))
                dragIsOn = !lastGrabbedOn;
            else
                dragIsOn = onDistance < offDistance;
            lastGrabbedOn = dragIsOn;
            float thumbX = dragIsOn ? onX : offX;
            // A grab on the thumb itself keeps the offset (no jump); a click on the track moves the thumb there.
            grabOffset = Mathf.Abs(x - thumbX) <= Pad ? thumbX - x : 0f;
            dragging = true;
            began = false;
            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
            DragTo(x + grabOffset);
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (!dragging || !this.HasPointerCapture(evt.pointerId))
                return;
            DragTo(LaneX(evt.position) + grabOffset);
            evt.StopPropagation();
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (!dragging)
                return;
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            EndDrag();
            evt.StopPropagation();
        }

        private void DragTo(float laneX)
        {
            float width = lane.layout.width;
            if (float.IsNaN(width) || width <= 0f)
                return;
            SetFromDrag(dragIsOn, FromFraction(laneX / width));
        }

        // One change from a drag: updates the thumb and reports it (the begin callback comes before the first change).
        internal void SetFromDrag(bool isOn, float value)
        {
            if (Mathf.Approximately(value, isOn ? onValue : offValue))
                return;
            if (!began)
            {
                began = true;
                if (onBegin != null)
                    onBegin();
            }
            if (isOn)
                onValue = value;
            else
                offValue = value;
            Refresh();
            if (onChanged != null)
                onChanged(isOn, value);
        }

        private void EndDrag()
        {
            if (!dragging)
                return;
            dragging = false;
            if (began)
            {
                began = false;
                if (onEnd != null)
                    onEnd();
            }
        }
    }
}
