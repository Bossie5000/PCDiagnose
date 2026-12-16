using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Rules;

public interface IRule
{
    string CheckId { get; }

    /// <summary>Judge raw collector data. May throw on missing keys; <see cref="Rules.Apply"/> turns that into Unavailable.</summary>
    (Severity Severity, string Title, string Detail) Evaluate(JsonObject data, DateTimeOffset now);
}
