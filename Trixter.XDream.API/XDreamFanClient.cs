using System;

namespace Trixter.XDream.API
{
#pragma warning disable IDE1006 // Naming Styles
    public interface XDreamFanClient
#pragma warning restore IDE1006 // Naming Styles
    {
        event XDreamStateFanUpdatedDelegate<XDreamFanClient> StateUpdated;

        /// <summary>
        /// The fan voltage.
        /// What this means, in terms of volume of air being moved is unknown. 
        /// </summary>
        int FanVoltage { get; }

        /// <summary>
        /// The number of milliseconds of no signal before the last received fan voltage is replaced with 0.
        /// </summary>
        int FanVoltageTimeoutMilliseconds { get; set; }
    }
}