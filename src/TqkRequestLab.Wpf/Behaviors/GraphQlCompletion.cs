using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using TqkRequestLab.Protocols.Http.GraphQl;
using TqkRequestLab.Protocols.Http.GraphQl.Models;

namespace TqkRequestLab.Wpf.Behaviors;

/// <summary>
/// Gợi ý cơ bản cho editor query GraphQL: gõ chữ cái đầu của một từ (hoặc Ctrl+Space) thì mở danh sách
/// field của type đang đứng trong (suy theo cặp ngoặc nhọn từ type gốc query/mutation/subscription), kèm từ khoá và tên type.
/// Chưa nạp schema thì chỉ có từ khoá.
/// </summary>
public static class GraphQlCompletion
{
    private static readonly string[] _keywords = ["query", "mutation", "subscription", "fragment", "on", "true", "false", "null"];

    public static readonly DependencyProperty SchemaProperty = DependencyProperty.RegisterAttached(
        "Schema", typeof(GraphQlSchema), typeof(GraphQlCompletion), new PropertyMetadata(null, OnSchemaChanged));

    private static readonly DependencyProperty IsHookedProperty =
        DependencyProperty.RegisterAttached("IsHooked", typeof(bool), typeof(GraphQlCompletion));

    private static readonly DependencyProperty WindowProperty =
        DependencyProperty.RegisterAttached("Window", typeof(CompletionWindow), typeof(GraphQlCompletion));

    public static GraphQlSchema? GetSchema(DependencyObject d) => (GraphQlSchema?)d.GetValue(SchemaProperty);

    public static void SetSchema(DependencyObject d, GraphQlSchema? value) => d.SetValue(SchemaProperty, value);

    /// <summary>Gắn cả khi schema null (Binding ban đầu có thể là null) để vẫn gợi ý từ khoá.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(GraphQlCompletion), new PropertyMetadata(false, OnSchemaChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static void OnSchemaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextEditor editor || (bool)editor.GetValue(IsHookedProperty)) return;
        editor.SetValue(IsHookedProperty, true);
        editor.TextArea.TextEntered += (_, args) =>
        {
            if (args.Text.Length == 1 && (char.IsLetter(args.Text[0]) || args.Text[0] == '_') && editor.GetValue(WindowProperty) is null)
            {
                int offset = editor.CaretOffset;
                // Chỉ mở ở chữ cái đầu của từ để không bật lại liên tục khi đang gõ.
                if (offset >= 2 && IsWordChar(editor.Document.GetCharAt(offset - 2))) return;
                Show(editor, offset - 1);
            }
        };
        editor.TextArea.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
            {
                args.Handled = true;
                int start = editor.CaretOffset;
                while (start > 0 && IsWordChar(editor.Document.GetCharAt(start - 1))) start--;
                Show(editor, start);
            }
        };
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static void Show(TextEditor editor, int wordStart)
    {
        List<GraphQlCompletionData> items = BuildItems(GetSchema(editor), editor.Document.GetText(0, wordStart));
        if (items.Count == 0) return;
        CompletionWindow window = new(editor.TextArea) { StartOffset = wordStart, CloseWhenCaretAtBeginning = true };
        window.Background = (Brush?)editor.TryFindResource("Brush.Surface") ?? window.Background;
        window.Foreground = editor.Foreground;
        foreach (GraphQlCompletionData item in items) window.CompletionList.CompletionData.Add(item);
        editor.SetValue(WindowProperty, window);
        window.Closed += (_, _) => editor.ClearValue(WindowProperty);
        window.Show();
        string typed = editor.Document.GetText(wordStart, editor.CaretOffset - wordStart);
        if (typed.Length > 0) window.CompletionList.SelectItem(typed);
    }

    /// <summary>Field của type đang đứng trong trước, rồi tới từ khoá và tên type.</summary>
    internal static List<GraphQlCompletionData> BuildItems(GraphQlSchema? schema, string textBefore)
    {
        List<GraphQlCompletionData> items = new();
        HashSet<string> seen = new();
        if (schema is not null && FindEnclosingType(schema, textBefore) is { } type && schema.Types.TryGetValue(type, out IReadOnlyList<GraphQlField>? fields))
            foreach (GraphQlField f in fields)
                if (seen.Add(f.Name)) items.Add(new GraphQlCompletionData(f.Name, $"{type}.{f.Name}: {f.TypeName}" + (f.Description is null ? "" : "\n" + f.Description), 2));
        foreach (string k in _keywords)
            if (seen.Add(k)) items.Add(new GraphQlCompletionData(k, "keyword", 0));
        if (schema is not null)
            foreach (string t in schema.Types.Keys.Order())
                if (seen.Add(t)) items.Add(new GraphQlCompletionData(t, "type", 1));
        return items;
    }

    /// <summary>
    /// Suy type đang đứng trong bằng cách quét các từ và ngoặc nhọn phía trước con trỏ; bỏ qua nội dung trong ngoặc tròn (đối số, biến),
    /// chuỗi và comment. Không suy được (fragment, field lạ) thì null.
    /// </summary>
    internal static string? FindEnclosingType(GraphQlSchema schema, string text)
    {
        Stack<string?> stack = new();
        string? lastWord = null;
        string? operation = null;
        string? onType = null;
        int parens = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '#')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '"')
            {
                i++;
                while (i < text.Length && text[i] != '"') i += text[i] == '\\' ? 2 : 1;
                continue;
            }
            if (c == '(') { parens++; continue; }
            if (c == ')') { parens = Math.Max(0, parens - 1); continue; }
            if (parens > 0) continue;
            if (IsWordChar(c))
            {
                int start = i;
                while (i + 1 < text.Length && IsWordChar(text[i + 1])) i++;
                string word = text[start..(i + 1)];
                if (stack.Count == 0 && word is "query" or "mutation" or "subscription" or "fragment") operation = word;
                if (lastWord == "on") onType = word;
                lastWord = word;
                continue;
            }
            if (c == '{')
            {
                string? type;
                if (onType is not null) type = onType;
                else if (stack.Count == 0)
                    type = operation switch
                    {
                        "mutation" => schema.MutationType,
                        "subscription" => schema.SubscriptionType,
                        "fragment" => null,
                        _ => schema.QueryType,
                    };
                else type = stack.Peek() is { } parent && lastWord is not null ? schema.FindFieldType(parent, lastWord) : null;
                stack.Push(type);
                onType = null;
                lastWord = null;
                continue;
            }
            if (c == '}')
            {
                if (stack.Count > 0) stack.Pop();
                if (stack.Count == 0) operation = null;
                lastWord = null;
            }
        }
        return stack.Count > 0 ? stack.Peek() : null;
    }
}
