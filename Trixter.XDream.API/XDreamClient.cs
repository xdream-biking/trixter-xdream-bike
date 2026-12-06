namespace Trixter.XDream.API
{
#pragma warning disable IDE1006 // Naming Styles
    public interface XDreamClient
#pragma warning restore IDE1006 // Naming Styles
    {
        event XDreamStateUpdatedDelegate<XDreamClient> StateUpdated;
        event System.EventHandler Disconnected;

        /// <summary>
        /// Gets or sets the maximum time in milliseconds without a valid packet before disconnection.
        /// The serial client checks this every 100 milliseconds. A value of zero disables the timeout.
        /// </summary>
        int DisconnectTimeoutMilliseconds { get; set; }
        int Resistance { get; set; }
    }
}
