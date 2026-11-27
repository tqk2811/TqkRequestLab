using System.Windows.Media;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace TqkRequestLab.Wpf.Behaviors;

/// <summary>Một mục gợi ý của <see cref="GraphQlCompletion"/>.</summary>
public class GraphQlCompletionData : ICompletionData
{
    public GraphQlCompletionData(string text, string description, double priority)
    {
        Text = text;
        Description = description;
        Priority = priority;
    }

    public ImageSource? Image => null;

    public string Text { get; }

    public object Content => Text;

    public object Description { get; }

    public double Priority { get; }

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        => textArea.Document.Replace(completionSegment, Text);
}
