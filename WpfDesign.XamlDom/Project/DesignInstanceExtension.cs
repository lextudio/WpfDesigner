using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Markup;

namespace ICSharpCode.WpfDesign.XamlDom
{
	/// <summary>
	/// A class which implements the DesignInstanceExtension normally defined in the Blend Namespace.
	/// </summary>
	public class DesignInstanceExtension : MarkupExtension
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="DesignInstanceExtension"/> class, for <c>{d:DesignInstance Type=...}</c>.
		/// </summary>
		public DesignInstanceExtension()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="DesignInstanceExtension"/> class.
		/// </summary>
		/// <param name="type">The type to create.</param>
		public DesignInstanceExtension(Type type)
		{
			this.Type = type;
		}

		/// <summary>
		/// Gets or sets the type to create.
		/// Use <see cref="IsDesignTimeCreatable"/> to specify whether an instance of your type or a designer-generated substitute type is created.
		/// </summary>
		public Type Type {
			get { return type; }
			set { type = value; created = null; }
		}

		/// <summary>
		/// Gets or sets if the design instance is created from your type (true) or of a designer-generated substitute type (false). 
		/// </summary>
		public bool IsDesignTimeCreatable {
			get { return isDesignTimeCreatable; }
			set { isDesignTimeCreatable = value; created = null; }
		}

		/// <summary>
		/// Gets or sets if the design instance is a list of the specified type. 
		/// </summary>
		public bool CreateList {
			get { return createList; }
			set { createList = value; created = null; }
		}

		/// <summary>How many items <see cref="CreateList"/> gives.</summary>
		const int ListLength = 3;

		Type type;
		bool isDesignTimeCreatable;
		bool createList;
		Lazy<object> created;

		/// <summary>
		/// The instance or list, or null: without <see cref="IsDesignTimeCreatable"/> the author did not allow the designer to run the
		/// type's constructor. It is created once; what the constructor throws is thrown again by every call.
		/// </summary>
		public object CreateInstance()
		{
			if (created == null)
				created = new Lazy<object>(Create);
			return created.Value;
		}

		object Create()
		{
			if (type == null || !isDesignTimeCreatable)
				return null;
			if (!createList)
				return Activator.CreateInstance(type);
			var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
			for (int i = 0; i < ListLength; i++)
				list.Add(Activator.CreateInstance(type));
			return list;
		}

		/// <inheritdoc/>
		public override object ProvideValue(IServiceProvider serviceProvider)
		{
			return CreateInstance();
		}
	}
}
