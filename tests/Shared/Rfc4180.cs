using System.Text;

namespace UmbracoSample.Tests.Support;

/// <summary>
/// A reader for RFC 4180 text, written from the RFC for these tests: records end with CRLF; a field is either quoted,
/// with a doubled quote for each quote inside and any character allowed, or unquoted, with no comma, quote, CR or LF.
/// Anything else is refused, so the writer cannot pass by producing text a spreadsheet would read differently. Shared by
/// the domain tests of the writer and the integration tests that read the downloaded list.
/// </summary>
public static class Rfc4180
{
    public static List<List<string>> Parse(string text)
    {
        var records = new List<List<string>>();
        var position = 0;
        while (position < text.Length)
        {
            var record = new List<string>();
            while (true)
            {
                record.Add(Field(text, ref position));
                if (position < text.Length && text[position] == ',')
                {
                    position++;
                    continue;
                }

                if (position + 1 < text.Length && text[position] == '\r' && text[position + 1] == '\n')
                {
                    position += 2;
                    break;
                }

                throw new FormatException($"Expected a comma or CRLF at {position}.");
            }

            records.Add(record);
        }

        return records;
    }

    private static string Field(string text, ref int position)
    {
        var field = new StringBuilder();
        if (position < text.Length && text[position] == '"')
        {
            position++;
            while (true)
            {
                if (position >= text.Length)
                {
                    throw new FormatException("A quoted field is not closed.");
                }

                if (text[position] == '"')
                {
                    if (position + 1 < text.Length && text[position + 1] == '"')
                    {
                        field.Append('"');
                        position += 2;
                        continue;
                    }

                    position++;
                    return field.ToString();
                }

                field.Append(text[position++]);
            }
        }

        while (position < text.Length && text[position] is not (',' or '\r'))
        {
            if (text[position] is '"' or '\n')
            {
                throw new FormatException($"An unquoted field holds a quote or line feed at {position}.");
            }

            field.Append(text[position++]);
        }

        return field.ToString();
    }
}
