namespace OpcUaBrowser;

/// <summary>
/// Handles console input with tab-completion support
/// </summary>
public class ConsoleReader
{
    private readonly Func<string, List<string>> _completionProvider;
    private readonly List<string> _history = [];
    private int _historyIndex = -1;

    public ConsoleReader(Func<string, List<string>> completionProvider)
    {
        _completionProvider = completionProvider;
    }

    /// <summary>
    /// Safely set cursor position with bounds checking
    /// </summary>
    private static bool SafeSetCursorPosition(int left, int top)
    {
        try
        {
            if (left < 0 || top < 0 || left >= Console.BufferWidth || top >= Console.BufferHeight)
            {
                return false;
            }
            Console.SetCursorPosition(left, top);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Read a line with tab-completion and history support
    /// </summary>
    public string? ReadLine(int promptEndPosition = 0)
    {
        var buffer = new List<char>();
        var cursorPos = 0;
        var completionIndex = -1;
        var completions = new List<string>();
        var originalInput = string.Empty;
        _historyIndex = _history.Count;
        var lineStartLeft = promptEndPosition;
        var lineStartTop = Console.CursorTop;

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    ClearCompletionHint(lineStartLeft, lineStartTop, buffer.Count);
                    Console.WriteLine();
                    var result = new string([.. buffer]);
                    if (!string.IsNullOrWhiteSpace(result))
                    {
                        _history.Add(result);
                    }
                    return result;

                case ConsoleKey.Tab:
                    HandleTabCompletion(buffer, ref cursorPos, ref completionIndex, ref completions, ref originalInput, lineStartLeft, lineStartTop);
                    break;

                case ConsoleKey.Backspace:
                    if (cursorPos > 0)
                    {
                        buffer.RemoveAt(cursorPos - 1);
                        cursorPos--;
                        ResetCompletion(ref completionIndex, ref completions);
                        ClearCompletionHint(lineStartLeft, lineStartTop, buffer.Count + 1);
                        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
                    }
                    break;

                case ConsoleKey.Delete:
                    if (cursorPos < buffer.Count)
                    {
                        buffer.RemoveAt(cursorPos);
                        ResetCompletion(ref completionIndex, ref completions);
                        ClearCompletionHint(lineStartLeft, lineStartTop, buffer.Count + 1);
                        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
                    }
                    break;

                case ConsoleKey.LeftArrow:
                    if (cursorPos > 0)
                    {
                        cursorPos--;
                        SafeSetCursorPosition(lineStartLeft + cursorPos, lineStartTop);
                    }
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.RightArrow:
                    if (cursorPos < buffer.Count)
                    {
                        cursorPos++;
                        SafeSetCursorPosition(lineStartLeft + cursorPos, lineStartTop);
                    }
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.Home:
                    cursorPos = 0;
                    SafeSetCursorPosition(lineStartLeft, lineStartTop);
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.End:
                    cursorPos = buffer.Count;
                    SafeSetCursorPosition(lineStartLeft + cursorPos, lineStartTop);
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.UpArrow:
                    if (_historyIndex > 0)
                    {
                        _historyIndex--;
                        SetBufferFromHistory(buffer, ref cursorPos, lineStartLeft, lineStartTop);
                    }
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.DownArrow:
                    if (_historyIndex < _history.Count - 1)
                    {
                        _historyIndex++;
                        SetBufferFromHistory(buffer, ref cursorPos, lineStartLeft, lineStartTop);
                    }
                    else if (_historyIndex == _history.Count - 1)
                    {
                        _historyIndex = _history.Count;
                        buffer.Clear();
                        cursorPos = 0;
                        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
                    }
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                case ConsoleKey.Escape:
                    buffer.Clear();
                    cursorPos = 0;
                    ClearCompletionHint(lineStartLeft, lineStartTop, 0);
                    RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
                    ResetCompletion(ref completionIndex, ref completions);
                    break;

                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        buffer.Insert(cursorPos, key.KeyChar);
                        cursorPos++;
                        ResetCompletion(ref completionIndex, ref completions);
                        ClearCompletionHint(lineStartLeft, lineStartTop, buffer.Count);
                        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
                    }
                    break;
            }
        }
    }

    private void HandleTabCompletion(
        List<char> buffer,
        ref int cursorPos,
        ref int completionIndex,
        ref List<string> completions,
        ref string originalInput,
        int lineStartLeft,
        int lineStartTop)
    {
        var currentInput = new string([.. buffer]);

        // First tab press - get completions
        if (completionIndex == -1)
        {
            originalInput = currentInput;
            completions = _completionProvider(currentInput);

            if (completions.Count == 0)
            {
                return;
            }

            completionIndex = 0;
        }
        else
        {
            // Cycle through completions
            completionIndex = (completionIndex + 1) % completions.Count;
        }

        // Apply completion
        var completion = completions[completionIndex];
        var previousLength = buffer.Count;
        buffer.Clear();
        buffer.AddRange(completion);
        cursorPos = buffer.Count;
        
        // Clear old content and redraw
        ClearCompletionHint(lineStartLeft, lineStartTop, Math.Max(previousLength, buffer.Count));
        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);

        // Show available completions if multiple
        if (completions.Count > 1)
        {
            ShowCompletionHint(completions, completionIndex, lineStartLeft, lineStartTop, buffer.Count);
        }
    }

    private static void ShowCompletionHint(List<string> completions, int currentIndex, int lineStartLeft, int lineStartTop, int bufferLength)
    {
        // Check if we have space to show hints below the input line
        if (lineStartTop + 1 >= Console.BufferHeight || !SafeSetCursorPosition(0, lineStartTop + 1))
        {
            return;
        }
        
        Console.ForegroundColor = ConsoleColor.DarkGray;
        
        for (var i = 0; i < Math.Min(completions.Count, 10); i++) // Limit shown completions
        {
            var displayName = ExtractLastSegment(completions[i]);
            if (i == currentIndex)
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write($"[{displayName}] ");
                Console.ForegroundColor = ConsoleColor.DarkGray;
            }
            else
            {
                Console.Write($"{displayName} ");
            }
        }

        if (completions.Count > 10)
        {
            Console.Write($"... +{completions.Count - 10} more");
        }
        
        Console.ResetColor();

        // Clear to end of line
        var remaining = Console.WindowWidth - Console.CursorLeft - 1;
        if (remaining > 0)
        {
            Console.Write(new string(' ', remaining));
        }

        // Move cursor back to input line
        SafeSetCursorPosition(lineStartLeft + bufferLength, lineStartTop);
    }

    private static void ClearCompletionHint(int lineStartLeft, int lineStartTop, int bufferLength)
    {
        // Only clear if there's a line below within buffer bounds
        if (lineStartTop + 1 < Console.BufferHeight && SafeSetCursorPosition(0, lineStartTop + 1))
        {
            Console.Write(new string(' ', Console.WindowWidth - 1));
            SafeSetCursorPosition(lineStartLeft + bufferLength, lineStartTop);
        }
    }

    private static string ExtractLastSegment(string completion)
    {
        // Extract just the node name from "cd NodeName" format
        var parts = completion.Split(' ', 2);
        if (parts.Length > 1)
        {
            var path = parts[1];
            var lastSlash = path.LastIndexOf('/');
            return lastSlash >= 0 ? path[(lastSlash + 1)..] : path;
        }
        return completion;
    }

    private void SetBufferFromHistory(List<char> buffer, ref int cursorPos, int lineStartLeft, int lineStartTop)
    {
        var previousLength = buffer.Count;
        buffer.Clear();
        if (_historyIndex >= 0 && _historyIndex < _history.Count)
        {
            buffer.AddRange(_history[_historyIndex]);
        }
        cursorPos = buffer.Count;
        
        // Clear any extra characters from previous longer content
        if (SafeSetCursorPosition(lineStartLeft, lineStartTop))
        {
            Console.Write(new string(' ', Math.Max(previousLength, buffer.Count) + 1));
        }
        
        RedrawLine(buffer, cursorPos, lineStartLeft, lineStartTop);
    }

    private static void ResetCompletion(ref int completionIndex, ref List<string> completions)
    {
        completionIndex = -1;
        completions = [];
    }

    private static void RedrawLine(List<char> buffer, int cursorPos, int lineStartLeft, int lineStartTop)
    {
        if (!SafeSetCursorPosition(lineStartLeft, lineStartTop))
        {
            return;
        }
        
        var line = new string([.. buffer]);
        Console.Write(line);
        
        // Clear any remaining characters from previous longer input
        var clearLength = Console.WindowWidth - lineStartLeft - line.Length - 1;
        if (clearLength > 0)
        {
            Console.Write(new string(' ', clearLength));
        }
        
        // Position cursor
        SafeSetCursorPosition(lineStartLeft + cursorPos, lineStartTop);
    }
}
