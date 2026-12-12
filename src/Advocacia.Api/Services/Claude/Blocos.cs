using System.Text.Json;
using System.Text.Json.Nodes;

namespace Advocacia.Api.Services.Claude;

/// <summary>
/// Monta blocos de conteúdo no formato JSON da API. Guardamos e reenviamos tudo como JSON cru,
/// assim o histórico volta para a API exatamente como foi (exigência dos blocos de raciocínio).
/// </summary>
public static class Blocos
{
    public static JsonElement Texto(string texto) => Elemento(new JsonObject
    {
        ["type"] = "text",
        ["text"] = texto,
    });

    /// <summary>PDF já enviado para a Files API.</summary>
    public static JsonElement DocumentoArquivo(string fileId, string titulo) => Elemento(new JsonObject
    {
        ["type"] = "document",
        ["source"] = new JsonObject { ["type"] = "file", ["file_id"] = fileId },
        ["title"] = titulo,
    });

    /// <summary>Documento em texto puro (TXT ou minuta).</summary>
    public static JsonElement DocumentoTexto(string conteudo, string titulo) => Elemento(new JsonObject
    {
        ["type"] = "document",
        ["source"] = new JsonObject { ["type"] = "text", ["media_type"] = "text/plain", ["data"] = conteudo },
        ["title"] = titulo,
    });

    public static JsonElement ResultadoFerramenta(string toolUseId, IEnumerable<JsonElement> conteudo, bool erro) => Elemento(new JsonObject
    {
        ["type"] = "tool_result",
        ["tool_use_id"] = toolUseId,
        ["content"] = new JsonArray(conteudo.Select(c => JsonNode.Parse(c.GetRawText())).ToArray()),
        ["is_error"] = erro,
    });

    public static string Serializar(IEnumerable<JsonElement> blocos) =>
        JsonSerializer.Serialize(blocos.ToList());

    public static List<JsonElement> Desserializar(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateArray().Select(e => e.Clone()).ToList();

    private static JsonElement Elemento(JsonObject o) => JsonSerializer.SerializeToElement(o);
}
