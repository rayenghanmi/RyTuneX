using RyTuneX.Services;
using System.Text.Json.Serialization;

namespace RyTuneX.Core.Serialization;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]

[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, ItemRollbackService.ServiceStateSnapshot>))]

public partial class RyTuneXJsonContext : JsonSerializerContext;
