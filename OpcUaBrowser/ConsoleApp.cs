using Opc.Ua;

namespace OpcUaBrowser;

/// <summary>
/// Main console application with REPL loop
/// </summary>
public class ConsoleApp
{
    private readonly OpcUaClient _client;
    private readonly ConsoleReader _reader;
    private NodePath? _nodePath;
    private bool _running = true;
    private int _promptEndPosition;
    private readonly CliArguments _cliArgs;

    public ConsoleApp(string[]? args = null)
    {
        _client = new OpcUaClient();
        _reader = new ConsoleReader(GetCompletions);
        _cliArgs = CliArgumentParser.Parse(args ?? []);
    }

    public async Task RunAsync()
    {
        // Show help if requested
        if (_cliArgs.ShowHelp)
        {
            CliArgumentParser.PrintUsage();
            return;
        }

        // Non-interactive mode: execute single command from CLI
        if (!_cliArgs.IsInteractive)
        {
            await RunNonInteractiveAsync();
            return;
        }

        // Interactive mode: REPL loop
        PrintWelcome();

        while (_running)
        {
            PrintPrompt();
            _promptEndPosition = Console.CursorLeft;
            var input = _reader.ReadLine(_promptEndPosition);
            
            if (input == null)
            {
                break;
            }

            try
            {
                await ProcessCommandAsync(input);
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"Error: {ex.Message}");
                Console.ResetColor();
            }
        }

        await _client.DisconnectAsync();
        _client.Dispose();
    }

    /// <summary>
    /// Get completions for the current input (used for tab-completion)
    /// </summary>
    private List<string> GetCompletions(string input)
    {
        var completions = new List<string>();

        if (string.IsNullOrEmpty(input))
        {
            // Complete command names
            return ["cd", "cat", "clear", "connect", "dir", "disconnect", "exit", "export", "help", "ls", "pwd", "quit", "read", "tree"];
        }

        var parts = input.Split(' ', 2);
        var command = parts[0].ToLowerInvariant();

        // If no space yet, complete command names
        if (parts.Length == 1 && !input.EndsWith(' '))
        {
            var commands = new[] { "cd", "cat", "clear", "connect", "dir", "disconnect", "exit", "export", "help", "ls", "pwd", "quit", "read", "tree" };
            completions.AddRange(commands.Where(c => c.StartsWith(command, StringComparison.OrdinalIgnoreCase)));
            return completions;
        }

        // Complete arguments based on command
        var argument = parts.Length > 1 ? parts[1] : string.Empty;

        switch (command)
        {
            case "cd":
            case "ls":
            case "dir":
                completions.AddRange(GetPathCompletions(command, argument));
                break;

            case "read":
            case "cat":
                completions.AddRange(GetNodeCompletions(command, argument, NodeClass.Variable));
                break;

            case "connect":
                // Provide common OPC UA URL patterns
                if (string.IsNullOrEmpty(argument))
                {
                    completions.Add("connect opc.tcp://localhost:4840");
                    completions.Add("connect opc.tcp://localhost:48010");
                }
                break;
        }

        return completions;
    }

    /// <summary>
    /// Get path completions for cd/ls commands
    /// </summary>
    private List<string> GetPathCompletions(string command, string partialPath)
    {
        var completions = new List<string>();

        if (!_client.IsConnected || _nodePath == null)
        {
            return completions;
        }

        try
        {
            NodeId browseNodeId;
            string prefix;

            if (string.IsNullOrEmpty(partialPath))
            {
                // Complete from current location
                browseNodeId = _nodePath.CurrentNodeId;
                prefix = $"{command} ";
            }
            else if (partialPath.Contains('/'))
            {
                // Path with segments - complete the last segment
                var lastSlash = partialPath.LastIndexOf('/');
                var parentPath = partialPath[..lastSlash];
                var partial = partialPath[(lastSlash + 1)..];

                if (string.IsNullOrEmpty(parentPath) || parentPath == "/")
                {
                    // Absolute path from root
                    browseNodeId = ObjectIds.RootFolder;
                    prefix = $"{command} /";
                }
                else
                {
                    // Navigate to parent to get siblings
                    var tempPath = CloneCurrentPath();
                    if (!tempPath.NavigateTo(parentPath))
                    {
                        return completions;
                    }
                    browseNodeId = tempPath.CurrentNodeId;
                    prefix = $"{command} {parentPath}/";
                }

                // Get children and filter
                var children = _client.Browse(browseNodeId);
                foreach (var child in children.Where(c => 
                    c.DisplayName.StartsWith(partial, StringComparison.OrdinalIgnoreCase)))
                {
                    completions.Add($"{prefix}{child.DisplayName}");
                }
            }
            else
            {
                // Simple name - complete from current location
                browseNodeId = _nodePath.CurrentNodeId;
                prefix = $"{command} ";

                // Also add .. if it matches
                if ("..".StartsWith(partialPath, StringComparison.OrdinalIgnoreCase))
                {
                    completions.Add($"{command} ..");
                }

                var children = _client.Browse(browseNodeId);
                foreach (var child in children.Where(c => 
                    c.DisplayName.StartsWith(partialPath, StringComparison.OrdinalIgnoreCase)))
                {
                    completions.Add($"{prefix}{child.DisplayName}");
                }
            }
        }
        catch
        {
            // Ignore errors during completion
        }

        return completions;
    }

    /// <summary>
    /// Get node completions filtered by node class
    /// </summary>
    private List<string> GetNodeCompletions(string command, string partialName, NodeClass? filterClass = null)
    {
        var completions = new List<string>();

        if (!_client.IsConnected || _nodePath == null)
        {
            return completions;
        }

        try
        {
            var children = _client.Browse(_nodePath.CurrentNodeId);
            var filtered = filterClass.HasValue 
                ? children.Where(c => c.NodeClass == filterClass.Value)
                : children;

            foreach (var child in filtered.Where(c => 
                string.IsNullOrEmpty(partialName) || 
                c.DisplayName.StartsWith(partialName, StringComparison.OrdinalIgnoreCase)))
            {
                completions.Add($"{command} {child.DisplayName}");
            }
        }
        catch
        {
            // Ignore errors during completion
        }

        return completions;
    }

    /// <summary>
    /// Create a copy of the current path for temporary navigation
    /// </summary>
    private NodePath CloneCurrentPath()
    {
        var tempPath = new NodePath(_client);
        var segments = _nodePath!.CurrentPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var seg in segments)
        {
            tempPath.NavigateTo(seg);
        }
        return tempPath;
    }

    private async Task ProcessCommandAsync(string input)
    {
        var parsed = CommandParser.Parse(input);

        switch (parsed.Command)
        {
            case "connect":
                await ConnectAsync(parsed);
                break;
            case "disconnect":
                await DisconnectAsync();
                break;
            case "ls":
            case "dir":
                ListNodes(parsed);
                break;
            case "cd":
                ChangeDirectory(parsed);
                break;
            case "pwd":
                PrintWorkingDirectory();
                break;
            case "cat":
            case "read":
                ReadNode(parsed);
                break;
            case "export":
                ExportNodes(parsed);
                break;
            case "tree":
                PrintTree(parsed);
                break;
            case "help":
            case "?":
                PrintHelp();
                break;
            case "exit":
            case "quit":
                _running = false;
                Console.WriteLine("Goodbye!");
                break;
            case "clear":
            case "cls":
                Console.Clear();
                break;
            case "":
                break;
            default:
                Console.WriteLine($"Unknown command: {parsed.Command}. Type 'help' for available commands.");
                break;
        }
    }

    private async Task ConnectAsync(ParsedCommand command)
    {
        if (!command.HasArgument)
        {
            Console.WriteLine("Usage: connect <endpoint-url>");
            Console.WriteLine("Example: connect opc.tcp://localhost:4840");
            return;
        }

        Console.WriteLine($"Connecting to {command.Argument}...");
        await _client.ConnectAsync(command.Argument);
        _nodePath = new NodePath(_client);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("Connected successfully!");
        Console.ResetColor();
    }

    private async Task DisconnectAsync()
    {
        if (!_client.IsConnected)
        {
            Console.WriteLine("Not connected to any server.");
            return;
        }

        await _client.DisconnectAsync();
        _nodePath = null;
        Console.WriteLine("Disconnected.");
    }

    private void ListNodes(ParsedCommand command)
    {
        EnsureConnected();

        var nodeId = _nodePath!.CurrentNodeId;
        
        // If path argument provided, resolve it temporarily
        if (command.HasArgument && command.Argument != ".")
        {
            var tempPath = new NodePath(_client);
            // Navigate to current location first
            var currentSegments = _nodePath.CurrentPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            foreach (var seg in currentSegments)
            {
                tempPath.NavigateTo(seg);
            }
            
            if (!tempPath.NavigateTo(command.Argument))
            {
                Console.WriteLine($"Path not found: {command.Argument}");
                return;
            }
            nodeId = tempPath.CurrentNodeId;
        }

        var nodes = _client.Browse(nodeId);

        if (nodes.Count == 0)
        {
            Console.WriteLine("(empty)");
            return;
        }

        // Print header
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"{"Type",-12} {"Name",-40} {"NodeId"}");
        Console.WriteLine(new string('-', 80));
        Console.ResetColor();

        foreach (var node in nodes.OrderBy(n => n.NodeClass).ThenBy(n => n.DisplayName))
        {
            var typeStr = GetNodeTypeString(node.NodeClass);
            var color = GetNodeColor(node.NodeClass);

            Console.ForegroundColor = color;
            Console.Write($"{typeStr,-12} ");
            Console.ResetColor();
            Console.WriteLine($"{node.DisplayName,-40} {node.NodeId}");
        }

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"Total: {nodes.Count} items");
        Console.ResetColor();
    }

    private void ChangeDirectory(ParsedCommand command)
    {
        EnsureConnected();

        if (!command.HasArgument)
        {
            Console.WriteLine("Usage: cd <path>");
            return;
        }

        if (!_nodePath!.NavigateTo(command.Argument))
        {
            Console.WriteLine($"Path not found: {command.Argument}");
        }
    }

    private void PrintWorkingDirectory()
    {
        EnsureConnected();
        Console.WriteLine(_nodePath!.CurrentPath);
    }

    private void ReadNode(ParsedCommand command)
    {
        EnsureConnected();

        if (!command.HasArgument)
        {
            Console.WriteLine("Usage: read <node-name>");
            return;
        }

        var child = _client.FindChild(_nodePath!.CurrentNodeId, command.Argument);
        if (child == null)
        {
            Console.WriteLine($"Node not found: {command.Argument}");
            return;
        }

        if (child.NodeClass != NodeClass.Variable)
        {
            Console.WriteLine($"Cannot read value: {command.Argument} is not a variable node");
            return;
        }

        var value = _client.ReadValue(child.NodeId);
        Console.WriteLine($"{child.DisplayName} = {value ?? "(null)"}");
    }

    private void ExportNodes(ParsedCommand command)
    {
        EnsureConnected();

        var filename = command.HasArgument ? command.Argument : "export.csv";
        
        var nodes = _client.Browse(_nodePath!.CurrentNodeId);

        using var writer = new StreamWriter(filename);
        writer.WriteLine("DisplayName,NodeClass,NodeId,BrowseName");

        foreach (var node in nodes.OrderBy(n => n.DisplayName))
        {
            writer.WriteLine($"\"{node.DisplayName}\",\"{node.NodeClass}\",\"{node.NodeId}\",\"{node.BrowseName}\"");
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Exported {nodes.Count} nodes to {filename}");
        Console.ResetColor();
    }

    private void PrintTree(ParsedCommand command)
    {
        EnsureConnected();

        var depth = 2;
        if (command.HasArgument && int.TryParse(command.Argument, out var parsedDepth))
        {
            depth = Math.Min(parsedDepth, 10); // Limit depth to avoid huge trees
        }

        Console.WriteLine(_nodePath!.CurrentPath);
        PrintTreeRecursive(_nodePath.CurrentNodeId, "", depth);
    }

    private void PrintTreeRecursive(NodeId nodeId, string indent, int remainingDepth)
    {
        if (remainingDepth <= 0)
            return;

        var nodes = _client.Browse(nodeId);
        var count = nodes.Count;
        var index = 0;

        foreach (var node in nodes.OrderBy(n => n.NodeClass).ThenBy(n => n.DisplayName))
        {
            index++;
            var isLast = index == count;
            var prefix = isLast ? "└── " : "├── ";
            var childIndent = isLast ? "    " : "│   ";

            Console.ForegroundColor = GetNodeColor(node.NodeClass);
            Console.WriteLine($"{indent}{prefix}{node.DisplayName}");
            Console.ResetColor();

            if (node.NodeClass == NodeClass.Object || node.NodeClass == NodeClass.View)
            {
                PrintTreeRecursive(node.NodeId, indent + childIndent, remainingDepth - 1);
            }
        }
    }

    private void EnsureConnected()
    {
        if (!_client.IsConnected || _nodePath == null)
        {
            throw new InvalidOperationException("Not connected. Use 'connect <url>' first.");
        }
    }

    private static string GetNodeTypeString(NodeClass nodeClass)
    {
        return nodeClass switch
        {
            NodeClass.Object => "[Object]",
            NodeClass.Variable => "[Variable]",
            NodeClass.Method => "[Method]",
            NodeClass.ObjectType => "[ObjType]",
            NodeClass.VariableType => "[VarType]",
            NodeClass.ReferenceType => "[RefType]",
            NodeClass.DataType => "[DataType]",
            NodeClass.View => "[View]",
            _ => $"[{nodeClass}]"
        };
    }

    private static ConsoleColor GetNodeColor(NodeClass nodeClass)
    {
        return nodeClass switch
        {
            NodeClass.Object => ConsoleColor.Blue,
            NodeClass.Variable => ConsoleColor.Green,
            NodeClass.Method => ConsoleColor.Yellow,
            NodeClass.View => ConsoleColor.Cyan,
            _ => ConsoleColor.Gray
        };
    }

    private void PrintPrompt()
    {
        if (_client.IsConnected && _nodePath != null)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write($"[{_client.ServerUrl}]");
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write($" {_nodePath.CurrentPath}");
            Console.ResetColor();
            Console.Write(" > ");
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write("(not connected)");
            Console.ResetColor();
            Console.Write(" > ");
        }
    }

    private static void PrintWelcome()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(@"
  ___  ____   ____   _   _    _      ____                                   
 / _ \|  _ \ / ___| | | | |  / \    | __ ) _ __ _____      _____  ___ _ __ 
| | | | |_) | |     | | | | / _ \   |  _ \| '__/ _ \ \ /\ / / __|/ _ \ '__|
| |_| |  __/| |___  | |_| |/ ___ \  | |_) | | | (_) \ V  V /\__ \  __/ |   
 \___/|_|    \____|  \___//_/   \_\ |____/|_|  \___/ \_/\_/ |___/\___|_|   
");
        Console.ResetColor();
        Console.WriteLine("Type 'help' for available commands or 'connect <url>' to get started.\n");
    }

    private static void PrintHelp()
    {
        Console.WriteLine(@"
Available Commands:
-------------------
  connect <url>      Connect to an OPC UA server
                     Example: connect opc.tcp://localhost:4840

  disconnect         Disconnect from the current server

  ls [path]          List nodes in the current (or specified) location
  dir [path]         Alias for ls

  cd <path>          Change to a different node (like changing directories)
                     Use '..' to go up, '/' for root, or node names

  pwd                Print the current path

  read <node>        Read the value of a variable node
  cat <node>         Alias for read

  tree [depth]       Display a tree view of nodes (default depth: 2)

  export [file]      Export current node listing to CSV (default: export.csv)

  clear              Clear the console
  cls                Alias for clear

  help               Show this help message
  ?                  Alias for help

  exit               Exit the application
  quit               Alias for exit

Navigation Examples:
-------------------
  cd Objects                    Navigate to Objects folder
  cd Objects/Server             Navigate to nested path
  cd ..                         Go up one level
  cd /                          Go to root
  ls Objects                    List nodes in Objects without navigating
");

    }

    /// <summary>
    /// Run commands from command-line arguments (non-interactive mode)
    /// </summary>
    private async Task RunNonInteractiveAsync()
    {
        try
        {
            // Connect to server if specified
            if (!string.IsNullOrEmpty(_cliArgs.ServerUrl))
            {
                await _client.ConnectAsync(_cliArgs.ServerUrl);
                _nodePath = new NodePath(_client);
            }
            else if (_cliArgs.Command != "help")
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Error: --server option is required for non-interactive mode");
                Console.ResetColor();
                Console.WriteLine();
                CliArgumentParser.PrintUsage();
                Environment.ExitCode = 1;
                return;
            }

            // Execute the command
            await ExecuteCliCommandAsync();
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: {ex.Message}");
            Console.ResetColor();
            Environment.ExitCode = 1;
        }
        finally
        {
            if (_client.IsConnected)
            {
                await _client.DisconnectAsync();
            }
            _client.Dispose();
        }
    }

    /// <summary>
    /// Execute command from CLI arguments
    /// </summary>
    private async Task ExecuteCliCommandAsync()
    {
        if (string.IsNullOrEmpty(_cliArgs.Command))
        {
            return;
        }

        // Navigate to path if specified
        if (!string.IsNullOrEmpty(_cliArgs.Path) && _nodePath != null)
        {
            // For commands that need navigation, navigate first
            if (_cliArgs.Command is "export" or "read" or "cat")
            {
                // Path might be to a specific node, handle in command
            }
            else
            {
                // Navigate to the path for ls, tree, etc.
                if (!_nodePath.NavigateTo(_cliArgs.Path))
                {
                    throw new InvalidOperationException($"Path not found: {_cliArgs.Path}");
                }
            }
        }

        switch (_cliArgs.Command)
        {
            case "export":
                await ExecuteExportAsync();
                break;

            case "read":
            case "cat":
                ExecuteRead();
                break;

            case "ls":
            case "dir":
                ExecuteList();
                break;

            case "tree":
                ExecuteTree();
                break;

            case "pwd":
                ExecutePwd();
                break;

            default:
                throw new InvalidOperationException($"Unknown command: {_cliArgs.Command}");
        }
    }

    private async Task ExecuteExportAsync()
    {
        EnsureConnected();

        var nodeId = _nodePath!.CurrentNodeId;
        
        // Navigate to path if specified
        if (!string.IsNullOrEmpty(_cliArgs.Path))
        {
            var tempPath = new NodePath(_client);
            if (!tempPath.NavigateTo(_cliArgs.Path))
            {
                throw new InvalidOperationException($"Path not found: {_cliArgs.Path}");
            }
            nodeId = tempPath.CurrentNodeId;
        }

        var filename = _cliArgs.OutputFile ?? "export.csv";
        var nodes = _client.Browse(nodeId);

        using var writer = new StreamWriter(filename);
        writer.WriteLine("DisplayName,NodeClass,NodeId,BrowseName");

        foreach (var node in nodes.OrderBy(n => n.DisplayName))
        {
            writer.WriteLine($"\"{node.DisplayName}\",\"{node.NodeClass}\",\"{node.NodeId}\",\"{node.BrowseName}\"");
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Exported {nodes.Count} nodes to {filename}");
        Console.ResetColor();

        await Task.CompletedTask;
    }

    private void ExecuteRead()
    {
        EnsureConnected();

        if (string.IsNullOrEmpty(_cliArgs.Path))
        {
            throw new InvalidOperationException("Path argument is required for read command");
        }

        // Parse the path to get parent and node name
        var pathParts = _cliArgs.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (pathParts.Length == 0)
        {
            throw new InvalidOperationException("Invalid path");
        }

        var nodeName = pathParts[^1];
        var parentPath = pathParts.Length > 1 
            ? string.Join('/', pathParts[..^1]) 
            : string.Empty;

        NodeId parentNodeId;
        if (!string.IsNullOrEmpty(parentPath))
        {
            var tempPath = new NodePath(_client);
            if (!tempPath.NavigateTo(parentPath))
            {
                throw new InvalidOperationException($"Path not found: {parentPath}");
            }
            parentNodeId = tempPath.CurrentNodeId;
        }
        else
        {
            parentNodeId = _nodePath!.CurrentNodeId;
        }

        var child = _client.FindChild(parentNodeId, nodeName) ?? throw new InvalidOperationException($"Node not found: {nodeName}");
        if (child.NodeClass != NodeClass.Variable)
        {
            throw new InvalidOperationException($"Cannot read value: {nodeName} is not a variable node");
        }

        var value = _client.ReadValue(child.NodeId);
        Console.WriteLine($"{child.DisplayName} = {value ?? "(null)"}");
    }

    private void ExecuteList()
    {
        EnsureConnected();

        var nodeId = _nodePath!.CurrentNodeId;
        
        // Navigate to path if specified
        if (!string.IsNullOrEmpty(_cliArgs.Path))
        {
            var tempPath = new NodePath(_client);
            if (!tempPath.NavigateTo(_cliArgs.Path))
            {
                throw new InvalidOperationException($"Path not found: {_cliArgs.Path}");
            }
            nodeId = tempPath.CurrentNodeId;
        }

        var nodes = _client.Browse(nodeId);

        if (nodes.Count == 0)
        {
            Console.WriteLine("(empty)");
            return;
        }

        // Print header
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"{"Type",-12} {"Name",-40} {"NodeId"}");
        Console.WriteLine(new string('-', 80));
        Console.ResetColor();

        foreach (var node in nodes.OrderBy(n => n.NodeClass).ThenBy(n => n.DisplayName))
        {
            var typeStr = GetNodeTypeString(node.NodeClass);
            var color = GetNodeColor(node.NodeClass);

            Console.ForegroundColor = color;
            Console.Write($"{typeStr,-12} ");
            Console.ResetColor();
            Console.WriteLine($"{node.DisplayName,-40} {node.NodeId}");
        }

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"Total: {nodes.Count} items");
        Console.ResetColor();
    }

    private void ExecuteTree()
    {
        EnsureConnected();

        var depth = _cliArgs.Depth ?? 2;
        depth = Math.Min(depth, 10); // Limit depth to avoid huge trees

        var nodeId = _nodePath!.CurrentNodeId;
        var displayPath = _nodePath.CurrentPath;
        
        // Navigate to path if specified
        if (!string.IsNullOrEmpty(_cliArgs.Path))
        {
            var tempPath = new NodePath(_client);
            if (!tempPath.NavigateTo(_cliArgs.Path))
            {
                throw new InvalidOperationException($"Path not found: {_cliArgs.Path}");
            }
            nodeId = tempPath.CurrentNodeId;
            displayPath = tempPath.CurrentPath;
        }

        Console.WriteLine(displayPath);
        PrintTreeRecursive(nodeId, "", depth);
    }

    private void ExecutePwd()
    {
        EnsureConnected();
        Console.WriteLine(_nodePath!.CurrentPath);
    }
}
