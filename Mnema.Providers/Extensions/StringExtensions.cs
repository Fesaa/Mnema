using System;
using System.Net;
using HtmlAgilityPack;

namespace Mnema.Providers.Extensions;

internal static class StringExtensions
{
    extension(string html)
    {
        internal HtmlDocument ToHtmlDocument()
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var source = html.AsSpan();
            foreach (var node in doc.DocumentNode.Descendants())
            {
                if (node is HtmlTextNode text && text.ParentNode?.Name is not ("script" or "style")
                    && source.Slice(text.OuterStartIndex, text.OuterLength).Contains('&'))
                {
                    text.Text = WebUtility.HtmlDecode(text.Text);
                }

                if (!node.HasAttributes) continue;

                foreach (var attr in node.Attributes)
                {
                    if (attr.ValueLength > 0 && source.Slice(attr.ValueStartIndex, attr.ValueLength).Contains('&'))
                        attr.Value = WebUtility.HtmlDecode(attr.Value);
                }
            }

            return doc;
        }
    }
}
