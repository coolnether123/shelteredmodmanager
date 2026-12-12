using System.Net;

namespace Manager.Core.Services
{
    /// <summary>
    /// Configures TLS 1.1/1.2 on .NET 3.5 lazily on the first network call
    /// so Manager startup never touches ServicePointManager or System.Configuration
    /// before the main window paints.
    /// </summary>
    internal static class NetworkSecurityConfig
    {
        private static readonly object Sync = new object();
        private static volatile bool _configured;

        internal static void EnsureConfigured()
        {
            if (_configured)
                return;

            lock (Sync)
            {
                if (_configured)
                    return;
                try
                {
                    // .NET 3.5 does not expose TLS 1.1/1.2 enum values by name.
                    const SecurityProtocolType Tls11 = (SecurityProtocolType)768;
                    const SecurityProtocolType Tls12 = (SecurityProtocolType)3072;

                    ServicePointManager.Expect100Continue = false;
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls | Tls11 | Tls12;
                }
                catch
                {
                    try
                    {
                        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls;
                    }
                    catch { }
                }
                finally
                {
                    _configured = true;
                }
            }
        }
    }
}
