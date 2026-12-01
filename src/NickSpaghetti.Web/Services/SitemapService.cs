using System.Text;
using System.Xml;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Services;

public static class SitemapService
{
    private const string SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";

    public static string BuildSitemap(string origin, IReadOnlyList<Post> posts, IReadOnlyList<Project> projects)
    {
        string baseUrl = origin.TrimEnd('/');
        using MemoryStream ms = new(1024);
        XmlWriterSettings settings = new()
        {
            OmitXmlDeclaration = false,
            Indent = true,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };

        using (XmlWriter writer = XmlWriter.Create(ms, settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("urlset", SitemapNs);

            WriteUrl(writer, $"{baseUrl}/", null);
            WriteUrl(writer, $"{baseUrl}/projects", null);
            WriteUrl(writer, $"{baseUrl}/devlogs", null);
            WriteUrl(writer, $"{baseUrl}/about", null);

            foreach (Project project in projects)
            {
                WriteUrl(writer, $"{baseUrl}/projects/{project.Slug}", project.UpdatedAt);
            }

            foreach (Post post in posts)
            {
                WriteUrl(writer, $"{baseUrl}/posts/{post.Slug}", post.UpdatedAt ?? post.PublishedAt);
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static void WriteUrl(XmlWriter writer, string loc, string? lastMod)
    {
        writer.WriteStartElement("url", SitemapNs);
        writer.WriteElementString("loc", SitemapNs, loc);
        if (!string.IsNullOrWhiteSpace(lastMod))
        {
            writer.WriteElementString("lastmod", SitemapNs, lastMod);
        }

        writer.WriteEndElement();
    }
}
