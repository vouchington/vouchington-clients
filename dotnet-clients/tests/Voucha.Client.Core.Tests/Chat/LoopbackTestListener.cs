using System.Net;
using System.Net.Sockets;

namespace Voucha.Client.Core.Tests.Chat;

/// <summary>
/// The one place Core tests ask the OS for a loopback port. CI has no reserved runner port range,
/// so, like the Fetch-safe loopback helper the Node tests use, this binds an OS-assigned port. It
/// is the binder listed in the no-raw-ephemeral-port allow entry in .no-mistakes.yml.
/// </summary>
internal static class LoopbackTestListener
{
  /// <summary>Returns the listener unstarted, so a caller can set socket options such as DualMode first.</summary>
  internal static TcpListener Create(IPAddress address) => new TcpListener(address, 0);
}
