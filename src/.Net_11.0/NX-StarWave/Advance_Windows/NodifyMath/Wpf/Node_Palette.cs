using NodeNetwork_Math;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;

namespace NodifyMath
{
    /// <summary>One entry of the node list (left panel and right-click menu).</summary>
    public sealed class Palette_Entry : Observable_Object
    {
        public Palette_Entry(string name, NodeCategory category, string description, string background_Hex, Func<Flow_Node> create, string key = null)
        {
            Name_ = name;
            Category = category;
            Description = description;
            Background_Hex_ = background_Hex;
            Create = create;
            Key = key ?? name;
        }

        private string Name_;
        public string Name { get => Name_; set => Set(ref Name_, value); }

        public NodeCategory Category { get; }
        public string Category_Name => Category_Display_Name(Category);
        public string Description { get; }

        private string Background_Hex_;
        public string Background_Hex { get => Background_Hex_; set => Set(ref Background_Hex_, value); }

        public Func<Flow_Node> Create { get; }

        /// <summary>Identifies entries that can be replaced (remote channels, custom expressions with the same name).</summary>
        public string Key { get; }

        public static string Category_Display_Name(NodeCategory category) => category switch
        {
            NodeCategory.Basic_Math => "Basic Math",
            NodeCategory.Advance_Math => "Advanced Math",
            NodeCategory.Math_Expressions => "Math Expressions",
            NodeCategory.Statictics => "Statistics",
            NodeCategory.Oscilloscope_Channels => "Oscilloscope Channels",
            NodeCategory.YT_Graphs => "YT Graphs",
            NodeCategory.Histogram_Graphs => "Histogram Graphs",
            NodeCategory.FFT_Graphs => "FFT Graphs",
            NodeCategory.Custom_1 => "Custom 1",
            NodeCategory.Custom_2 => "Custom 2",
            NodeCategory.Custom_3 => "Custom 3",
            _ => category.ToString().Replace('_', ' '),
        };
    }

    /// <summary>The searchable, categorized list of nodes that can be added.</summary>
    public sealed class Node_Palette : Observable_Object
    {
        public ObservableCollection<Palette_Entry> Entries { get; } = new ObservableCollection<Palette_Entry>();

        public ICollectionView View { get; }

        public Node_Palette()
        {
            var source = new CollectionViewSource { Source = Entries };
            View = source.View;
            View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Palette_Entry.Category_Name)));
            View.SortDescriptions.Add(new SortDescription(nameof(Palette_Entry.Category), ListSortDirection.Ascending));
            View.Filter = o => o is Palette_Entry e && (string.IsNullOrWhiteSpace(Search_Text)
                || e.Name.IndexOf(Search_Text, StringComparison.OrdinalIgnoreCase) >= 0
                || e.Category_Name.IndexOf(Search_Text, StringComparison.OrdinalIgnoreCase) >= 0
                || (e.Description ?? "").IndexOf(Search_Text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private string Search_Text_ = "";
        public string Search_Text
        {
            get => Search_Text_;
            set { if (Set(ref Search_Text_, value)) View.Refresh(); }
        }

        /// <summary>Adds an entry, replacing an existing one with the same key.</summary>
        public void Add_Or_Replace(Palette_Entry entry)
        {
            var existing = Entries.FirstOrDefault(e => e.Key == entry.Key);
            if (existing != null) Entries[Entries.IndexOf(existing)] = entry;
            else Entries.Add(entry);
        }
    }
}
