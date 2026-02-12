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
    private const string c_applicationName = "OpcUaBrowser";

    public bool IsConnected => _session?.Connected ?? false;
    public string? ServerUrl { get; private set; }

    /// <summary>
    /// Connect to an OPC UA server (no security)
    /// </summary>
    public async Task ConnectAsync(string endpointUrl)
    {
        if (_session != null)
        {
            await DisconnectAsync();
        }

        var config = new ApplicationConfiguration
        {
            ApplicationName = c_applicationName,
            ApplicationUri = Utils.Format(@"urn:{0}:{1}", System.Net.Dns.GetHostName(), c_applicationName),
            ApplicationType = ApplicationType.Client,
            TransportConfigurations = [],
            TransportQuotas = new TransportQuotas { OperationTimeout = 60000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 360000 },
            TraceConfiguration = new TraceConfiguration(),
            CertificateValidator = new CertificateValidator
            {
                AutoAcceptUntrustedCertificates = true,
                MinimumCertificateKeySize = 1024,
                RejectSHA1SignedCertificates = false
            },
            SecurityConfiguration = new SecurityConfiguration
            {
                AutoAcceptUntrustedCertificates = true,
                MinimumCertificateKeySize = 1024,
                RejectSHA1SignedCertificates = false
            },
        };

        // Select endpoint without security
        var selectedEndpoint = CoreClientUtils.SelectEndpoint(endpointUrl, false, 5000);
        var endpointConfiguration = EndpointConfiguration.Create(config);
        var endpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfiguration);

        // Don't use any authentication
        _session = await Session.Create(
            configuration: config, 
            endpoint: endpoint, 
            updateBeforeConnect: false, 
            sessionName: c_applicationName, 
            sessionTimeout: 360000,
            identity: new UserIdentity(new AnonymousIdentityToken()), null);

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

        if (results != null && results.Count > 0)
        {
            var result = results[0];
            
            // Check for errors
            if (StatusCode.IsBad(result.StatusCode))
            {
                throw new InvalidOperationException($"Browse failed: {result.StatusCode}");
            }

            if (result.References != null)
            {
                foreach (var reference in result.References)
                {
                    nodes.Add(new OpcUaNode(
                        reference.DisplayName.Text,
                        ExpandedNodeId.ToNodeId(reference.NodeId, _session.NamespaceUris),
                        reference.NodeClass,
                        reference.BrowseName.ToString()));
                }
            }

            // Handle continuation point if there are more results
            byte[]? continuationPoint = result.ContinuationPoint;
            while (continuationPoint != null && continuationPoint.Length > 0)
            {
                var continuationPoints = new ByteStringCollection { continuationPoint };
                
                _session.BrowseNext(
                    null,
                    false,
                    continuationPoints,
                    out var nextResults,
                    out _);

                if (nextResults != null && nextResults.Count > 0)
                {
                    var nextResult = nextResults[0];
                    
                    if (nextResult.References != null)
                    {
                        foreach (var reference in nextResult.References)
                        {
                            nodes.Add(new OpcUaNode(
                                reference.DisplayName.Text,
                                ExpandedNodeId.ToNodeId(reference.NodeId, _session.NamespaceUris),
                                reference.NodeClass,
                                reference.BrowseName.ToString()));
                        }
                    }
                    
                    continuationPoint = nextResult.ContinuationPoint;
                }
                else
                {
                    break;
                }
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

    public void Dispose()
    {
        _session?.Dispose();
        GC.SuppressFinalize(this);
    }
}
