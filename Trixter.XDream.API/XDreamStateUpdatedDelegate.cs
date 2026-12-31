namespace Trixter.XDream.API
{
    public delegate void XDreamStateUpdatedDelegate<TSender>(TSender sender, XDreamState state);
    public delegate void XDreamStateFanUpdatedDelegate<TSender>(TSender sender, XDreamFanState state);
}
