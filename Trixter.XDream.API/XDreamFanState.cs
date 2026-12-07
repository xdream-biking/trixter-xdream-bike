using System;

namespace Trixter.XDream.API
{
    public interface XDreamFanState
    {
        DateTimeOffset TimeStamp { get; }

        int FanVoltage { get; }
    }
}