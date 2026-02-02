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
    private ApplicationInstance? _application;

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

        // Initialize the application instance (this properly initializes the SDK)
        _application = new ApplicationInstance
        {
            ApplicationName = "OpcUaBrowser",
            ApplicationType = ApplicationType.Client,
            ConfigSectionName = "OpcUaBrowser"
        };

        // Build configuration programmatically
        var config = new ApplicationConfiguration
        {
            ApplicationName = "OpcUaBrowser",
            ApplicationType = ApplicationType.Client,
            ApplicationUri = Utils.Format("urn:{0}:OpcUaBrowser", System.Net.Dns.GetHostName()),
            ProductUri = "urn:OpcUaBrowser",
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "OpcUaBrowser", "pki", "own"),
                    SubjectName = "CN=OpcUaBrowser, O=OpcUaBrowser, DC=" + System.Net.Dns.GetHostName()
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "OpcUaBrowser", "pki", "issuer")
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "OpcUaBrowser", "pki", "trusted")
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "OpcUaBrowser", "pki", "rejected")
                },
                AutoAcceptUntrustedCertificates = true,
                AddAppCertToTrustedStore = true,
                RejectSHA1SignedCertificates = false,
                MinimumCertificateKeySize = 1024
            },
            TransportConfigurations = new TransportConfigurationCollection(),
            TransportQuotas = new TransportQuotas
            {
                OperationTimeout = 15000,
                MaxStringLength = 1048576,
                MaxByteStringLength = 1048576,
                MaxArrayLength = 65535,
                MaxMessageSize = 4194304,
                MaxBufferSize = 65535,
                ChannelLifetime = 300000,
                SecurityTokenLifetime = 3600000
            },
            ClientConfiguration = new ClientConfiguration
            {
                DefaultSessionTimeout = 60000,
                WellKnownDiscoveryUrls = new StringCollection
                {
                    "opc.tcp://{0}:4840",
                    "http://{0}:52601/UADiscovery",
                    "http://{0}/UADiscovery/Default.svc"
                }
            },
            TraceConfiguration = new TraceConfiguration()
        };

        // Set and validate the configuration
        _application.ApplicationConfiguration = config;
        await config.Validate(ApplicationType.Client);

        // Check application certificate
        var hasAppCertificate = await _application.CheckApplicationInstanceCertificate(
            silent: true,
            minimumKeySize: 0);

        if (!hasAppCertificate)
        {
            throw new Exception("Application certificate could not be created or found.");
        }

        // Set up certificate validation callback to auto-accept
        config.CertificateValidator.CertificateValidation += (sender, e) =>
        {
            e.Accept = true;
        };

        // Select endpoint (without security for simplicity)
        var selectedEndpoint = CoreClientUtils.SelectEndpoint(endpointUrl, useSecurity: false);
        var endpointConfiguration = EndpointConfiguration.Create(config);
        var endpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfiguration);

        // Create session
        _session = await Session.Create(
            config,
            endpoint,
            false,
            "OpcUaBrowser Session",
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

    public void Dispose()
    {
        _session?.Dispose();
        GC.SuppressFinalize(this);
    }
}
