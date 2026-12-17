using MassiveDotNet.Http;

namespace MassiveDotNet.Rest;

/// <summary>
/// Snapshots across asset classes. Reached through <see cref="MassiveRestClient.Snapshots"/>.
/// </summary>
/// <remarks>
/// This is a <see langword="struct"/> wrapping the shared transport, so navigating to a group
/// costs no allocation. Endpoint methods live in the generated half of this partial type.
/// </remarks>
public readonly partial struct SnapshotsGroup
{
    private readonly MassiveHttpTransport _transport;

    internal SnapshotsGroup(MassiveHttpTransport transport) => _transport = transport;
}
