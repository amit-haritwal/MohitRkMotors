using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Services
{
    /// <summary>Stores a complete bill (header, items, payments) as text for the version history.</summary>
    public static class InvoiceSnapshotSerializer
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Invoice));

        public static string Serialize(Invoice invoice)
        {
            var sb = new StringBuilder();
            // Scanned or pasted text can hold control characters; they must not block saving a bill.
            var options = new XmlWriterSettings
            {
                OmitXmlDeclaration = true,
                CheckCharacters = false,
                NewLineHandling = NewLineHandling.Entitize
            };
            using (var writer = XmlWriter.Create(sb, options))
            {
                Serializer.Serialize(writer, invoice);
            }
            return sb.ToString();
        }

        public static Invoice Deserialize(string xml)
        {
            using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { CheckCharacters = false }))
            {
                return (Invoice)Serializer.Deserialize(reader);
            }
        }
    }
}
