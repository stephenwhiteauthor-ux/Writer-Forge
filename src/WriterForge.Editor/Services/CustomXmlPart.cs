using System.Windows;
using System.Windows.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Holds the document's custom XML part (Developer > XML Mapping) as an
    /// attached property on the FlowDocument, so it travels with the document
    /// instance rather than leaking across windows.
    /// </summary>
    public static class CustomXmlPart
    {
        public static readonly DependencyProperty XmlProperty =
            DependencyProperty.RegisterAttached("Xml", typeof(string), typeof(CustomXmlPart));

        public static string GetXml(FlowDocument document) =>
            (string?)document.GetValue(XmlProperty) ?? "";

        public static void SetXml(FlowDocument document, string xml) =>
            document.SetValue(XmlProperty, xml ?? "");
    }
}
