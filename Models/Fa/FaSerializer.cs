using System.Collections.Generic;
using System.Text;

namespace JediEdit.Models.Fa;

public static class FaSerializer
{
    public static string Serialize(IEnumerable<FaToken> tokens)
    {
        var sb = new StringBuilder();
        foreach (var token in tokens)
        {
            sb.Append(token.RawText);
        }

        return sb.ToString();
    }

    public static string Serialize(FaDocument document) => Serialize(document.Tokens);
}
