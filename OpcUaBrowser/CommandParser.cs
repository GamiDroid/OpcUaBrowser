namespace OpcUaBrowser;

/// <summary>
/// Represents a parsed command
/// </summary>
public record ParsedCommand(string Command, string[] Arguments)
{
    public string Argument => Arguments.Length > 0 ? Arguments[0] : string.Empty;
    public bool HasArgument => Arguments.Length > 0;
}

/// <summary>
/// Parses user input into commands
/// </summary>
public static class CommandParser
{
    public static ParsedCommand Parse(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new ParsedCommand(string.Empty, []);
        }

        var parts = input.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        
        if (parts.Length == 0)
        {
            return new ParsedCommand(string.Empty, []);
        }

        var command = parts[0].ToLowerInvariant();
        var arguments = parts.Length > 1 
            ? ParseArguments(parts[1]) 
            : [];

        return new ParsedCommand(command, arguments);
    }

    private static string[] ParseArguments(string argumentString)
    {
        var args = new List<string>();
        var current = string.Empty;
        var inQuotes = false;

        foreach (var c in argumentString)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == ' ' && !inQuotes)
            {
                if (!string.IsNullOrEmpty(current))
                {
                    args.Add(current);
                    current = string.Empty;
                }
            }
            else
            {
                current += c;
            }
        }

        if (!string.IsNullOrEmpty(current))
        {
            args.Add(current);
        }

        return [.. args];
    }
}
