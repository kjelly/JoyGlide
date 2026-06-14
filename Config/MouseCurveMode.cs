using System.Text.Json.Serialization;

namespace JoyGlide
{
    /// <summary>
    /// Selects how the right-stick deflection is mapped to mouse cursor speed.
    /// All curves are evaluated on a normalized magnitude in [0, 1] and produce
    /// a curve multiplier in [0, 1] which is then scaled by <see cref="AppConfig.MouseSpeed"/>.
    /// Serialized as a string in config.json (e.g. "Linear") for readability.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum MouseCurveMode
    {
        /// <summary>Direct linear mapping: small stick deflection = slow cursor. Recommended default.</summary>
        Linear = 0,

        /// <summary>
        /// Power curve: <c>mag ^ MouseSpeedExponent</c>. Exponent &gt; 1 slows small deflections
        /// and accelerates at the edge. Exponent &lt; 1 boosts small deflections (gamepad-like).
        /// </summary>
        Exponential = 1,

        /// <summary>
        /// Two-segment linear: below <c>PiecewiseMouseThreshold</c> the curve ramps from 0
        /// to <c>PiecewiseMouseLowSpeedMax</c> for fine aiming; above the threshold it ramps
        /// from that value to 1 for fast moves.
        /// </summary>
        Piecewise = 2,

        /// <summary>
        /// Smooth S-curve (smoothstep, then biased toward the ends). Gives a gentle
        /// start, a near-linear middle, and a gentle approach to maximum.
        /// </summary>
        SCurve = 3,
    }
}
