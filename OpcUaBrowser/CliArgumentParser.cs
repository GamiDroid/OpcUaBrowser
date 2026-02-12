namespace OpcUaBrowser;

/// <summary>
/// Represents parsed CLI arguments
/// </summary>
public class CliArguments
{
    public string? ServerUrl { get; set; }
    public string? Command { get; set; }
    public string? Path { get; set; }
    public string? OutputFile { get; set; }
    public int? Depth { get; set; }
    public bool ShowHelp { get; set; }
    public bool IsInteractive => string.IsNullOrEmpty(Command);
}

/// <summary>
/// Parses command-line arguments for the OPC UA Browser
/// </summary>
public static class CliArgumentParser
{
    public static CliArguments Parse(string[] args)
    {
        var result = new CliArguments();
        
        if (args.Length == 0)
        {
            return result;
        }

        var i = 0;
        while (i < args.Length)
        {
            var arg = args[i];

            switch (arg.ToLowerInvariant())
            {
                case "--server":
                case "-s":
                    if (i + 1 < args.Length)
                    {
                        result.ServerUrl = args[++i];
                    }
                    break;

                case "--help":
                case "-h":
                case "-?":
                    result.ShowHelp = true;
                    break;

                case "export":
                case "read":
                case "cat":
                case "ls":
                case "dir":
                case "tree":
                case "pwd":
                    result.Command = arg.ToLowerInvariant();
                    
                    // Get path argument if available
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--") && !args[i + 1].StartsWith('-'))
                    {
                        result.Path = args[++i];
                    }
                    
                    // For export, check for output file
                    if (result.Command == "export" && i + 1 < args.Length && !args[i + 1].StartsWith("--") && !args[i + 1].StartsWith('-'))
                    {
                        result.OutputFile = args[++i];
                    }
                    
                    // For tree, check for depth
                    if (result.Command == "tree" && result.Path != null && int.TryParse(result.Path, out var depth))
                    {
                        result.Depth = depth;
                        result.Path = null;
                    }
                    break;

                default:
                    // Unknown argument, might be a positional argument
                    if (!arg.StartsWith('-') && string.IsNullOrEmpty(result.Command))
                    {
                        // First positional arg is command
                        result.Command = arg.ToLowerInvariant();
                    }
                    break;
            }

            i++;
        }

        return result;
    }

    public static void PrintUsage()
    {
        Console.WriteLine(@"
OPC UA Browser - Command Line Interface

USAGE:
  Interactive mode:
    OpcUaBrowser

  Non-interactive mode:
    OpcUaBrowser [OPTIONS] COMMAND [ARGUMENTS]

OPTIONS:
  --server, -s <url>     OPC UA server endpoint URL
                         Example: opc.tcp://localhost:4840
  --help, -h             Show this help message

COMMANDS:
  export <path> [file]   Export nodes to CSV file
                         Example: OpcUaBrowser -s opc.tcp://localhost:4840 export Objects/Server server.csv

  read <path>            Read value of a variable node
                         Example: OpcUaBrowser -s opc.tcp://localhost:4840 read Objects/Server/ServerStatus

  ls [path]              List nodes at path (or current location)
  dir [path]             Alias for ls

  tree [depth]           Display tree view (default depth: 2, max: 10)
                         Example: OpcUaBrowser -s opc.tcp://localhost:4840 tree 3

  pwd                    Print working directory (shows root in non-interactive mode)

EXAMPLES:
  # Interactive mode
  OpcUaBrowser

  # Export nodes to CSV
  OpcUaBrowser --server opc.tcp://localhost:4840 export Objects/Server server-data.csv

  # Read a variable value
  OpcUaBrowser -s opc.tcp://localhost:4840 read Objects/Server/ServerStatus/CurrentTime

  # List nodes
  OpcUaBrowser --server opc.tcp://localhost:4840 ls Objects

  # Display tree structure
  OpcUaBrowser -s opc.tcp://localhost:4840 tree 3
");
    }
}
