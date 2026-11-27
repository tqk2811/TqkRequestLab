namespace TqkRequestLab.Protocols.Http.GraphQl.Models;

/// <summary>Một field (hoặc input field) của type trong schema.</summary>
/// <param name="TypeName">Type dạng SDL, vd <c>[User!]!</c>.</param>
public record GraphQlField(string Name, string TypeName, string? Description);
