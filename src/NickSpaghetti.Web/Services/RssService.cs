using System.Globalization;
using System.Text;
using System.Xml;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Services;

public static class RssService
{
    public static string BuildFeed(string siteOrigin, IReadOnlyList<Post> posts)
    {
        string baseUrl = siteOrigin.TrimEnd('/');
        using MemoryStream ms = new(1024);
        XmlWriterSettings settings = new()
        {
            Indent = true,
            OmitXmlDeclaration = false,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };

        using (XmlWriter writer = XmlWriter.Create(ms, settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("rss");
            writer.WriteAttributeString("version", "2.0");
            writer.WriteStartElement("channel");

            writer.WriteElementString("title", "Nick Spaghetti — Devlogs & Blog");
            writer.WriteElementString("link", baseUrl);
            writer.WriteElementString("description", "Repo projects and BeastCoast game development devlogs.");
            writer.WriteElementString("language", "en-us");

            foreach (Post post in posts)
            {
                writer.WriteStartElement("item");
                writer.WriteElementString("title", post.Title);
                string postUrl = $"{baseUrl}/posts/{post.Slug}";
                writer.WriteElementString("link", postUrl);
                writer.WriteElementString("guid", postUrl);
                writer.WriteElementString("description", post.Summary);
                writer.WriteElementString("category", post.Category);

                if (DateTimeOffset.TryParse(post.PublishedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset pubDate))
                {
                    writer.WriteElementString("pubDate", pubDate.ToString("R", CultureInfo.InvariantCulture));
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }
}
