using Opc.Ua;

namespace OpcUaBrowser;

/// <summary>
/// Manages the current path in the OPC UA address space
/// </summary>
public class NodePath
{
    private readonly Stack<PathSegment> _pathStack = new();
    private readonly OpcUaClient _client;

    public record PathSegment(string Name, NodeId NodeId);

    public NodePath(OpcUaClient client)
    {
        _client = client;
        Reset();
    }

    /// <summary>
    /// Current node ID
    /// </summary>
    public NodeId CurrentNodeId => _pathStack.Count > 0 
        ? _pathStack.Peek().NodeId 
        : ObjectIds.RootFolder;

    /// <summary>
    /// Current path as a string (like a file system path)
    /// </summary>
    public string CurrentPath
    {
        get
        {
            if (_pathStack.Count == 0)
                return "/";

            var segments = _pathStack.Reverse().Select(s => s.Name);
            return "/" + string.Join("/", segments);
        }
    }

    /// <summary>
    /// Reset to root
    /// </summary>
    public void Reset()
    {
        _pathStack.Clear();
    }

    /// <summary>
    /// Navigate to a child node by name
    /// </summary>
    public bool NavigateTo(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        // Handle special navigation
        if (name == "/")
        {
            Reset();
            return true;
        }

        if (name == "..")
        {
            return NavigateUp();
        }

        if (name == ".")
        {
            return true;
        }

        // Handle absolute paths
        if (name.StartsWith('/'))
        {
            return NavigateToAbsolutePath(name);
        }

        // Handle relative paths with multiple segments
        if (name.Contains('/'))
        {
            return NavigateToRelativePath(name);
        }

        // Find the child node
        var child = _client.FindChild(CurrentNodeId, name);
        if (child == null)
            return false;

        _pathStack.Push(new PathSegment(child.DisplayName, child.NodeId));
        return true;
    }

    /// <summary>
    /// Navigate up one level
    /// </summary>
    public bool NavigateUp()
    {
        if (_pathStack.Count == 0)
            return true; // Already at root

        _pathStack.Pop();
        return true;
    }

    private bool NavigateToAbsolutePath(string path)
    {
        // Save current state in case navigation fails
        var savedStack = new Stack<PathSegment>(_pathStack.Reverse());

        Reset();

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (!NavigateTo(segment))
            {
                // Restore previous state
                _pathStack.Clear();
                foreach (var item in savedStack)
                {
                    _pathStack.Push(item);
                }
                return false;
            }
        }

        return true;
    }

    private bool NavigateToRelativePath(string path)
    {
        // Save current state in case navigation fails
        var savedStack = new Stack<PathSegment>(_pathStack.Reverse());

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (!NavigateTo(segment))
            {
                // Restore previous state
                _pathStack.Clear();
                foreach (var item in savedStack)
                {
                    _pathStack.Push(item);
                }
                return false;
            }
        }

        return true;
    }
}
