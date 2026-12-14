#if UNITY_EDITOR
using System;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace ShanghaiVR.EditorTools
{
    public class PicoAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            const string android = "http://schemas.android.com/apk/res/android";
            var file = Path.Combine(path, "src/main/AndroidManifest.xml");
            var document = new XmlDocument();
            document.Load(file);
            var namespaces = new XmlNamespaceManager(document.NameTable);
            namespaces.AddNamespace("android", android);
            var manifest = document.DocumentElement;
            var application = document.SelectSingleNode("/manifest/application") as XmlElement;
            if (manifest == null || application == null)
                throw new InvalidOperationException("Generated Android manifest has no application: " + file);
            var metadata = Upsert(document, application, "meta-data", "pvr.app.type", android);
            metadata.SetAttribute("name", android, "pvr.app.type");
            metadata.SetAttribute("value", android, "vr");
            var filter = application.SelectSingleNode(
                "*[self::activity or self::activity-alias]/intent-filter[action[@android:name='android.intent.action.MAIN']]",
                namespaces) as XmlElement;
            if (filter == null)
                throw new InvalidOperationException("Generated Android manifest has no MAIN activity intent filter: " + file);
            var category = Upsert(document, filter, "category", "com.picovr.intent.category.VR", android);
            category.SetAttribute("name", android, "com.picovr.intent.category.VR");
            var headtracking = Upsert(document, manifest, "uses-feature", "android.hardware.vr.headtracking", android);
            headtracking.SetAttribute("name", android, "android.hardware.vr.headtracking");
            headtracking.SetAttribute("version", android, "1");
            headtracking.SetAttribute("required", android, "true");
            document.Save(file);
        }

        private static XmlElement Upsert(XmlDocument document, XmlElement parent, string elementName, string name, string android)
        {
            XmlElement result = null;
            foreach (XmlNode node in parent.SelectNodes(elementName))
            {
                var element = node as XmlElement;
                if (element == null || element.GetAttribute("name", android) != name) continue;
                if (result == null) result = element;
                else parent.RemoveChild(element);
            }
            if (result != null) return result;
            result = document.CreateElement(elementName);
            parent.AppendChild(result);
            return result;
        }
    }
}
#endif
