namespace TqkRequestLab.Core.Models;

/// <summary>Một file trong <c>environments/</c>.</summary>
public class EnvironmentSettings
{
    public required string Name { get; set; }

    public Dictionary<string, string> Variables { get; set; } = new();
}
