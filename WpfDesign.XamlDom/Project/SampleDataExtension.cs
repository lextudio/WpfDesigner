using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;

namespace ICSharpCode.WpfDesign.XamlDom
{
	/// <summary>
	/// <c>d:ItemsSource="{d:SampleData ItemCount=5}"</c>: items that only the designer shows, with a value for every binding of the
	/// target's item template, columns or display member.
	/// </summary>
	public class SampleDataExtension : MarkupExtension
	{
		const int NestedItemCount = 3;
		const int MaxDepth = 3;

		/// <summary>
		/// Gets or sets how many items are shown.
		/// </summary>
		public int ItemCount { get; set; } = 5;

		/// <inheritdoc/>
		public override object ProvideValue(IServiceProvider serviceProvider)
		{
			var target = serviceProvider?.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;
			// A slip of the finger in the count must not stop the designer.
			return Create(target?.TargetObject as ItemsControl, Math.Max(0, Math.Min(ItemCount, 1000)), 0);
		}

		static SampleList Create(ItemsControl target, int count, int depth)
		{
			var members = new Dictionary<string, Member>(StringComparer.Ordinal);
			if (target != null) {
				if (!string.IsNullOrEmpty(target.DisplayMemberPath))
					Add(members, target.DisplayMemberPath, typeof(string), null, depth);
				AddTemplate(members, target.ItemTemplate, depth);
				if (target is ListView listView && listView.View is GridView gridView) {
					foreach (var column in gridView.Columns) {
						Add(members, column.DisplayMemberBinding, typeof(string), null, depth);
						AddTemplate(members, column.CellTemplate, depth);
					}
				}
				if (target is DataGrid dataGrid) {
					foreach (var column in dataGrid.Columns) {
						if (column is DataGridBoundColumn bound)
							Add(members, bound.Binding, column is DataGridCheckBoxColumn ? typeof(bool) : typeof(string), null, depth);
						else if (column is DataGridTemplateColumn template)
							AddTemplate(members, template.CellTemplate, depth);
						else if (column is DataGridComboBoxColumn combo)
							Add(members, combo.SelectedValueBinding ?? combo.SelectedItemBinding ?? combo.TextBinding, typeof(string), null, depth);
					}
					if (members.Count == 0 && dataGrid.Columns.Count == 0 && dataGrid.AutoGenerateColumns) {
						members.Add("Name", new Member { Type = typeof(string) });
						members.Add("Number", new Member { Type = typeof(int) });
						members.Add("Selected", new Member { Type = typeof(bool) });
					}
				}
			}
			return new SampleList(members, count);
		}

		static void AddTemplate(Dictionary<string, Member> members, DataTemplate template, int depth)
		{
			if (template == null)
				return;
			try {
				if (template.LoadContent() is DependencyObject content)
					AddTree(members, content, depth);
			} catch (Exception x) {
				// Controls of the project are created here; without them there is less sample data, not no design.
				Debug.WriteLine("Sample data: the template could not be read - " + x.Message);
			}
		}

		static void AddTree(Dictionary<string, Member> members, DependencyObject element, int depth)
		{
			var values = element.GetLocalValueEnumerator();
			while (values.MoveNext()) {
				var property = values.Current.Property;
				var binding = BindingOperations.GetBindingBase(element, property);
				if (binding is MultiBinding multi) {
					foreach (var part in multi.Bindings)
						Add(members, part, typeof(string), null, depth);
				} else if (binding is PriorityBinding priority) {
					foreach (var part in priority.Bindings)
						Add(members, part, property.PropertyType, null, depth);
				} else {
					// The rest of this element has a data context of its own.
					if (binding != null && property == FrameworkElement.DataContextProperty)
						return;
					Add(members, binding, property.PropertyType, property == ItemsControl.ItemsSourceProperty ? element as ItemsControl : null, depth);
				}
			}
			foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
				AddTree(members, child, depth);
		}

		static void Add(Dictionary<string, Member> members, BindingBase bindingBase, Type type, ItemsControl nested, int depth)
		{
			if (bindingBase is Binding binding && binding.Source == null && binding.RelativeSource == null && binding.ElementName == null && binding.Path != null)
				Add(members, binding.Path.Path, type, nested, depth);
		}

		static void Add(Dictionary<string, Member> members, string path, Type type, ItemsControl nested, int depth)
		{
			if (string.IsNullOrEmpty(path))
				return;
			var names = path.Split('.');
			// Indexers and attached properties: nothing sensible can be made up for them.
			if (!names.All(name => name.Length > 0 && name.All(c => char.IsLetterOrDigit(c) || c == '_')))
				return;
			for (int i = 0; i < names.Length; i++) {
				if (!members.TryGetValue(names[i], out var member))
					members.Add(names[i], member = new Member());
				if (i < names.Length - 1) {
					members = member.Members ?? (member.Members = new Dictionary<string, Member>(StringComparer.Ordinal));
				} else if (nested != null && depth < MaxDepth) {
					member.Items = Create(nested, NestedItemCount, depth + 1);
				} else if (member.Type == null || member.Type == typeof(string) || member.Type == typeof(object)) {
					// Text can show every value, so the more special of two targets decides.
					member.Type = type;
				}
			}
		}

		static object CreateValue(string name, Type type, int index)
		{
			type = Nullable.GetUnderlyingType(type) ?? type;
			if (type == typeof(string) || type == typeof(object))
				return name + " " + (index + 1).ToString(CultureInfo.InvariantCulture);
			if (type == typeof(bool))
				return index % 2 == 0;
			if (type == typeof(DateTime))
				return new DateTime(2026, 1, 1).AddDays(index);
			if (type.IsEnum) {
				var values = Enum.GetValues(type);
				// Not every value in turn: a sample item with Visibility.Collapsed would look like a missing one.
				return values.Length == 0 ? null : values.GetValue(0);
			}
			if (typeof(ImageSource).IsAssignableFrom(type) && type.IsAssignableFrom(typeof(DrawingImage)))
				return Picture;
			if (type.IsAssignableFrom(typeof(SolidColorBrush)))
				return Brushes.SteelBlue;
			if (type.IsPrimitive && type != typeof(char))
				return Convert.ChangeType(10 * (index + 1) % 100, type, CultureInfo.InvariantCulture);
			if (type == typeof(decimal))
				return (decimal)(10 * (index + 1));
			return null;
		}

		static ImageSource picture;

		/// <summary>A plain picture: a sky with a hill.</summary>
		static ImageSource Picture {
			get {
				if (picture == null) {
					var group = new DrawingGroup();
					group.Children.Add(new GeometryDrawing(Brushes.LightSteelBlue, null, new RectangleGeometry(new Rect(0, 0, 64, 64))));
					group.Children.Add(new GeometryDrawing(Brushes.SteelBlue, null, Geometry.Parse("M0,64 L0,48 L22,26 L38,44 L46,36 L64,54 L64,64 Z")));
					picture = new DrawingImage(group);
					picture.Freeze();
				}
				return picture;
			}
		}

		/// <summary>What the bindings want of one property of an item.</summary>
		sealed class Member
		{
			public Type Type;
			public Dictionary<string, Member> Members;
			public SampleList Items;

			public Type ValueType {
				get { return Items != null ? typeof(IEnumerable) : Members != null || Type == null ? typeof(object) : Type; }
			}

			public object Create(string name, int index)
			{
				if (Items != null)
					return Items;
				if (Members != null)
					return new SampleItem(Members, index);
				return CreateValue(name, Type ?? typeof(string), index);
			}
		}

		/// <summary>The items. Typed, so that a DataGrid without columns generates them.</summary>
		sealed class SampleList : List<object>, ITypedList
		{
			readonly PropertyDescriptorCollection properties;

			public SampleList(Dictionary<string, Member> members, int count)
			{
				properties = Describe(members);
				for (int i = 0; i < count; i++)
					Add(new SampleItem(members, i));
			}

			public PropertyDescriptorCollection GetItemProperties(PropertyDescriptor[] listAccessors)
			{
				return listAccessors == null || listAccessors.Length == 0 ? properties : PropertyDescriptorCollection.Empty;
			}

			public string GetListName(PropertyDescriptor[] listAccessors)
			{
				return "";
			}
		}

		static PropertyDescriptorCollection Describe(Dictionary<string, Member> members)
		{
			return new PropertyDescriptorCollection(members.Select(x => (PropertyDescriptor)new SampleProperty(x.Key, x.Value.ValueType)).ToArray(), true);
		}

		/// <summary>One item, whose properties are the names that the bindings ask for.</summary>
		sealed class SampleItem : CustomTypeDescriptor
		{
			readonly Dictionary<string, Member> members;
			readonly int index;
			public readonly Dictionary<string, object> Values = new Dictionary<string, object>(StringComparer.Ordinal);

			public SampleItem(Dictionary<string, Member> members, int index)
			{
				this.members = members;
				this.index = index;
				foreach (var member in members)
					Values.Add(member.Key, member.Value.Create(member.Key, index));
			}

			public override PropertyDescriptorCollection GetProperties()
			{
				return Describe(members);
			}

			public override PropertyDescriptorCollection GetProperties(Attribute[] attributes)
			{
				return GetProperties();
			}

			public override object GetPropertyOwner(PropertyDescriptor pd)
			{
				return this;
			}

			/// <summary>What a list without a template shows.</summary>
			public override string ToString()
			{
				return "Item " + (index + 1).ToString(CultureInfo.InvariantCulture);
			}
		}

		sealed class SampleProperty : PropertyDescriptor
		{
			readonly Type type;

			public SampleProperty(string name, Type type)
				: base(name, null)
			{
				this.type = type;
			}

			public override Type ComponentType { get { return typeof(SampleItem); } }
			public override bool IsReadOnly { get { return false; } }
			public override Type PropertyType { get { return type; } }
			public override bool CanResetValue(object component) { return false; }
			public override object GetValue(object component) { return ((SampleItem)component).Values[Name]; }
			public override void ResetValue(object component) { }
			public override void SetValue(object component, object value) { ((SampleItem)component).Values[Name] = value; }
			public override bool ShouldSerializeValue(object component) { return false; }
		}
	}
}
