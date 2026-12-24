// Copyright (c) 2019 AlphaSierraPapa for the SharpDevelop Team
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy of this
// software and associated documentation files (the "Software"), to deal in the Software
// without restriction, including without limitation the rights to use, copy, modify, merge,
// publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
// to whom the Software is furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
// INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
// FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xaml;
using System.Xml;
using System.Xml.XPath;

namespace ICSharpCode.WpfDesign.XamlDom
{
	/// <summary>
	/// Contains template related helper methods.
	/// </summary>
	public static class TemplateHelper
	{
		/// <summary>
		/// Gets a <see cref="FrameworkTemplate"/> based on the specified parameters.
		/// </summary>
		/// <param name="xmlElement">The xml element to get template xaml from.</param>
		/// <param name="parentObject">The <see cref="XamlObject"/> to use as source for resources and contextual information.</param>
		/// <returns>A <see cref="FrameworkTemplate"/> based on the specified parameters.</returns>
		public static FrameworkTemplate GetFrameworkTemplate(XmlElement xmlElement, XamlObject parentObject)
		{

			var nav = xmlElement.CreateNavigator();

			var ns = new Dictionary<string, string>();
			while (true)
			{
				var nsInScope = nav.GetNamespacesInScope(XmlNamespaceScope.ExcludeXml);
				foreach (var ak in nsInScope)
				{
					if (!ns.ContainsKey(ak.Key) && ak.Key != "")
						ns.Add(ak.Key, ak.Value);
				}
				if (!nav.MoveToParent())
					break;
			}
			
			xmlElement = (XmlElement)xmlElement.CloneNode(true);
			ApplyDesignTimeValues(xmlElement, parentObject.OwnerDocument.TypeFinder);
				
			foreach (var dictentry in ns.ToList())
			{
				var value = dictentry.Value;
				if (value.StartsWith("clr-namespace") && !value.Contains(";assembly=")) {
					if (!string.IsNullOrEmpty(parentObject.OwnerDocument.CurrentProjectAssemblyName)) {
						value += ";assembly=" + parentObject.OwnerDocument.CurrentProjectAssemblyName;
					}
				}
				xmlElement.SetAttribute("xmlns:" + dictentry.Key, value);
			}

			var keyAttrib = xmlElement.GetAttribute("Key", XamlConstants.XamlNamespace);

			if (string.IsNullOrEmpty(keyAttrib)) {
				xmlElement.SetAttribute("Key", XamlConstants.XamlNamespace, "$$temp&&§§%%__");
			}

			var xaml = xmlElement.OuterXml;
			xaml = "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/netfx/2007/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + xaml + "</ResourceDictionary>";
			StringReader stringReader = new StringReader(xaml);
			XmlReader xmlReader = XmlReader.Create(stringReader);
			var xamlReader = new XamlXmlReader(xmlReader, parentObject.ServiceProvider.SchemaContext);

			var seti = new XamlObjectWriterSettings();

			var resourceDictionary = new ResourceDictionary();
			var obj = parentObject;
			while (obj != null)
			{
				if (obj.Instance is ResourceDictionary)
				{
					var r = obj.Instance as ResourceDictionary;
					foreach (var k in r.Keys)
					{
						if (!resourceDictionary.Contains(k))
							resourceDictionary.Add(k, r[k]);
					}
				}
				else if (obj.Instance is FrameworkElement)
				{
					var r = ((FrameworkElement)obj.Instance).Resources;
					foreach (var k in r.Keys)
					{
						if (!resourceDictionary.Contains(k))
							resourceDictionary.Add(k, r[k]);
					}
				}

				obj = obj.ParentObject;
			}

			seti.BeforePropertiesHandler = (s, e) =>
			{
				if (seti.BeforePropertiesHandler != null)
				{
					var rr = e.Instance as ResourceDictionary;
					rr.MergedDictionaries.Add(resourceDictionary);
					seti.BeforePropertiesHandler = null;
				}
			};

			var writer = new XamlObjectWriter(parentObject.ServiceProvider.SchemaContext, seti);

			XamlServices.Transform(xamlReader, writer);

			var result = (ResourceDictionary)writer.Result;

			var enr = result.Keys.GetEnumerator();
			enr.MoveNext();
			var rdKey = enr.Current;

			var template = result[rdKey] as FrameworkTemplate;
			
			result.Remove(rdKey);
			return template;
		}

		
		/// <summary>
		/// System.Xaml builds the template and does not know design-time values, so its copy of the XML gets them as ordinary ones:
		/// <c>d:Text="Sample"</c> replaces <c>Text</c>. What has no meaning there (<c>d:DataContext</c>, <c>{d:...}</c>) is left out.
		/// </summary>
		static void ApplyDesignTimeValues(XmlElement element, XamlTypeFinder typeFinder)
		{
			var elementType = typeFinder.GetType(element.NamespaceURI, element.LocalName);
			foreach (var attribute in element.Attributes.Cast<XmlAttribute>().Where(x => x.NamespaceURI == XamlConstants.DesignTimeNamespace).ToList()) {
				var isValue = XamlParser.IsDesignTimeValue(attribute);
				element.RemoveAttributeNode(attribute);
				if (elementType == null || !isValue || IsDesignTimeExtension(element, attribute.Value)
				    || XamlParser.FindDesignTimeProperty(typeFinder, null, elementType, attribute.LocalName) == null)
					continue;
				RemovePropertyElement(element, attribute.LocalName);
				element.SetAttribute(attribute.LocalName, attribute.Value);
			}
			foreach (var child in element.ChildNodes.OfType<XmlElement>().ToList()) {
				var copy = child;
				if (child.NamespaceURI == XamlConstants.DesignTimeNamespace) {
					if (XamlParser.IsDesignTimePropertyElement(child)) {
						if (elementType == null || XamlParser.FindDesignTimeProperty(typeFinder, null, elementType, child.LocalName) == null) {
							element.RemoveChild(child);
							continue;
						}
						var propertyName = child.LocalName.Substring(child.LocalName.IndexOf('.') + 1);
						element.RemoveAttribute(propertyName);
						RemovePropertyElement(element, propertyName);
					}
					copy = element.OwnerDocument.CreateElement(child.LocalName, XamlConstants.PresentationNamespace);
					foreach (var attribute in child.Attributes.Cast<XmlAttribute>().ToList())
						copy.SetAttributeNode(child.RemoveAttributeNode(attribute));
					while (child.FirstChild != null)
						copy.AppendChild(child.FirstChild);
					element.ReplaceChild(copy, child);
				}
				ApplyDesignTimeValues(copy, typeFinder);
			}
		}

		static bool IsDesignTimeExtension(XmlElement element, string value)
		{
			var colon = value.IndexOf(':');
			return colon > 0 && value.StartsWith("{", StringComparison.Ordinal)
				&& element.GetNamespaceOfPrefix(value.Substring(1, colon - 1).Trim()) == XamlConstants.DesignTimeNamespace;
		}

		static void RemovePropertyElement(XmlElement element, string propertyName)
		{
			foreach (var child in element.ChildNodes.OfType<XmlElement>()
			         .Where(x => x.NamespaceURI != XamlConstants.DesignTimeNamespace && x.LocalName == element.LocalName + "." + propertyName).ToList())
				element.RemoveChild(child);
		}

		private static Stream GenerateStreamFromString(string s)
		{
			MemoryStream stream = new MemoryStream();
			StreamWriter writer = new StreamWriter(stream);
			writer.Write(s);
			writer.Flush();
			stream.Position = 0;
			return stream;
		}
	}
}
