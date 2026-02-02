using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;

namespace OpcUaBrowser;

/// <summary>
/// Represents a node in the OPC UA address space
/// </summary>
public record OpcUaNode(
    string DisplayName,
    NodeId NodeId,
    NodeClass NodeClass,
    string BrowseName);

/// <summary>
/// Client for connecting to and browsing OPC UA servers
/// </summary>
public class OpcUaClient : IDisposable
{
    private Session? _session;
    private ApplicationConfiguration? _config;

    public bool IsConnected => _session?.Connected ?? false;
    public string? ServerUrl { get; private set; }

    /// <summary>
    /// Connect to an OPC UA server
    /// </summary>
    public async Task ConnectAsync(string endpointUrl)
    {
        if (_session != null)
        {
            await DisconnectAsync();
        }

        _config = await CreateConfigurationAsync();

        var selectedEndpoint = CoreClientUtils.SelectEndpoint(endpointUrl, useSecurity: false);
        var endpointConfiguration = EndpointConfiguration.Create(_config);
        var endpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfiguration);

        _session = await Session.Create(
            _config,
            endpoint,
            false,
            "OpcUaBrowser",
            60000,
            new UserIdentity(new AnonymousIdentityToken()),
            null);

        ServerUrl = endpointUrl;
    }

    /// <summary>
    /// Disconnect from the current server
    /// </summary>
    public async Task DisconnectAsync()
    {
        if (_session != null)
        {
            await _session.CloseAsync();
            _session.Dispose();
            _session = null;
            ServerUrl = null;
        }
    }

    /// <summary>
    /// Browse children of the specified node
    /// </summary>
    public List<OpcUaNode> Browse(NodeId nodeId)
    {
        if (_session == null)
        {
            throw new InvalidOperationException("Not connected to a server");
        }

        var browseDescription = new BrowseDescription
        {
            NodeId = nodeId,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            NodeClassMask = 0,
            ResultMask = (uint)BrowseResultMask.All
        };

        var nodesToBrowse = new BrowseDescriptionCollection { browseDescription };

        _session.Browse(
            null,
            null,
            0,
            nodesToBrowse,
            out var results,
            out _);

        var nodes = new List<OpcUaNode>();

        if (results != null && results.Count > 0 && results[0].References != null)
        {
            foreach (var reference in results[0].References)
            {
                nodes.Add(new OpcUaNode(
                    reference.DisplayName.Text,
                    ExpandedNodeId.ToNodeId(reference.NodeId, _session.NamespaceUris),
                    reference.NodeClass,
                    reference.BrowseName.ToString()));
            }
        }

        return nodes;
    }

    /// <summary>
    /// Browse the root node
    /// </summary>
    public List<OpcUaNode> BrowseRoot()
    {
        return Browse(ObjectIds.RootFolder);
    }

    /// <summary>
    /// Find a child node by display name
    /// </summary>
    public OpcUaNode? FindChild(NodeId parentNodeId, string childName)
    {
        var children = Browse(parentNodeId);
        return children.FirstOrDefault(c => 
            c.DisplayName.Equals(childName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Read the value of a variable node
    /// </summary>
    public object? ReadValue(NodeId nodeId)
    {
        if (_session == null)
        {
            throw new InvalidOperationException("Not connected to a server");
        }

        var value = _session.ReadValue(nodeId);
        return value.Value;
    }

    private static async Task<ApplicationConfiguration> CreateConfigurationAsync()
    {
        var config = new ApplicationConfiguration
        {
            ApplicationName = "OpcUaBrowser",
            ApplicationType = ApplicationType.Client,
            ApplicationUri = "urn:OpcUaBrowser",
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier(),
                AutoAcceptUntrustedCertificates = true,
                AddAppCertToTrustedStore = false
            },
            TransportConfigurations = new TransportConfigurationCollection(),
            TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60000 }
        };

        await config.Validate(ApplicationType.Client);
        
        return config;
    }

    public void Dispose()
    {
        _session?.Dispose();
        GC.SuppressFinalize(this);
    }
}
