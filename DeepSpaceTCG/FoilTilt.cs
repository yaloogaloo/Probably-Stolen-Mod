using UnityEngine;

namespace DeepSpaceTCG
{
    internal static class FoilTilt
    {
        public static Vector2 Step(Vector2 previous, Vector2 point, Rect rect, bool tracking, float dt)
        {
            bool over = tracking && rect.Contains(point);
            Vector2 target = Vector2.zero;
            if (over)
            {
                point -= rect.center;
                target = new Vector2(Mathf.Clamp(point.x / Mathf.Max(1, rect.width * .5f), -1, 1),
                                     Mathf.Clamp(point.y / Mathf.Max(1, rect.height * .5f), -1, 1));
            }
            Vector2 next = Vector2.Lerp(previous, target, 1 - Mathf.Exp(-(over ? 10f : 8f) * dt));
            return (next - target).sqrMagnitude < .000001f ? target : next;
        }

        // Zoom only. YGO samples the rotating face and passes the damped
        // coordinates (without the hover envelope) to its foil material.
        public static Quaternion Preview(ref Vector2 tilt, ref float hover, Vector2 local,
                                         Rect rect, bool hit, float dt)
        {
            bool over = hit && rect.Contains(local);
            if (over)
            {
                float nx = Mathf.Clamp(local.x / Mathf.Max(1f, rect.width), -.5f, .5f);
                float ny = Mathf.Clamp(local.y / Mathf.Max(1f, rect.height), -.5f, .5f);
                tilt.x = Mathf.Lerp(tilt.x, nx * 2f, 1f - Mathf.Exp(-10f * dt));
                tilt.y = Mathf.Lerp(tilt.y, ny * 2f, 1f - Mathf.Exp(-10f * dt));
            }
            hover = Mathf.MoveTowards(hover, over ? 1f : 0f, dt * 5.5f);
            if (!over)
            {
                tilt.x = Mathf.Lerp(tilt.x, 0f, 1f - Mathf.Exp(-8f * dt));
                tilt.y = Mathf.Lerp(tilt.y, 0f, 1f - Mathf.Exp(-8f * dt));
            }
            tilt.x = Mathf.Clamp(tilt.x, -1f, 1f);
            tilt.y = Mathf.Clamp(tilt.y, -1f, 1f);
            float tip = 7f * hover;
            return Quaternion.Euler(-tilt.y * tip, tilt.x * tip, -tilt.x * tip * .35f);
        }
    }
}
