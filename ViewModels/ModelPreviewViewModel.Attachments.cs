using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Avalonia.Media;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private int _nextId, _selectedItem;
    private string _itemPath = "", _mount = "Right hand";
    public ImmutableArray<Attachment> Attachments { get; private set; } = [];
    public sealed record ItemChoice(int Index, string Label)
    {
        public override string ToString() => Label;
    }

    public ItemChoice[] ItemNames
    {
        get
        {
            var items = new List<ItemChoice> { new(0, "Body") };
            void Branch(int parent, int depth)
            {
                foreach (var child in Attachments.Where(i => i.Parent == parent))
                {
                    items.Add(new(Attachments.IndexOf(child) + 1, new string(' ', depth * 3) + child.Label));
                    Branch(child.Id, depth + 1);
                }
            }
            if (HasQuickItem)
            {
                items.Add(new(Attachments.Length + 1, $"   Hand · {EquipmentPath}"));
                Branch(-1, 2);
            }
            Branch(0, 1);
            return items.ToArray();
        }
    }
    public ItemChoice? ActiveItem
    {
        get => ItemNames.FirstOrDefault(item => item.Index == ItemIndex);
        set { if (value != null && value.Index != ItemIndex) ItemIndex = value.Index; }
    }

    private bool HasQuickItem => AssetIndex.IsPreviewModel(EquipmentPath);
    private bool QuickSelected => HasQuickItem && ItemIndex == Attachments.Length + 1;
    public string[] Mounts => ["Right hand", "Left hand", "Hips", "Back", "Torso",
        .. (SelectedAttachment == null ? AllNodes().Where(n => n.Kind != ModelPart.Surface).Select(n => n.Name)
        : Preview?.Items.FirstOrDefault(i => i.Id == SelectedAttachment.Id)?.Sockets.Select(t => t.Name) ?? [])];
    public string Mount { get => _mount; set => this.RaiseAndSetIfChanged(ref _mount, value ?? ""); }
    public string ItemPath { get => _itemPath; set => this.RaiseAndSetIfChanged(ref _itemPath, value ?? ""); }
    private Attachment? SelectedAttachment => QuickSelected
        ? QuickItem
        : _selectedItem > 0 && _selectedItem <= Attachments.Length ? Attachments[_selectedItem - 1] : null;
    public int ItemIndex
    {
        get => _selectedItem;
        set
        {
            if (value < 0 || value > Attachments.Length + (HasQuickItem ? 1 : 0)) return;
            if (_pickedItem != null && value != _selectedItem)
            {
                _pickedItem = null;
                this.RaisePropertyChanged(nameof(SurfaceDetails));
            }
            this.RaiseAndSetIfChanged(ref _selectedItem, value);
            this.RaisePropertyChanged(nameof(ActiveItem));
            this.RaisePropertyChanged(nameof(Mounts));
            RefreshItemSettings();
            RefreshColour();
        }
    }

    private void RefreshItems(int index)
    {
        this.RaisePropertyChanged(nameof(ItemNames));
        ItemIndex = index;
        Loading = LoadAsync(true);
    }

    public void AddItem() => MountItem([], "");

    private void MountItem(ImmutableArray<SaberBlade> blades, string skin)
    {
        if (!AssetIndex.IsPreviewModel(ItemPath) || Mount.Length == 0 || Attachments.Length + (HasQuickItem ? 1 : 0) >= 32)
        {
            Status = "Choose a mount and an MD3 or GLM file. Up to 32 items are supported.";
            return;
        }
        int parent = SelectedAttachment?.Id ?? 0;
        int depth = 1;
        for (int id = parent; id != 0; id = id < 0 ? 0 : Attachments.First(item => item.Id == id).Parent) depth++;
        if (depth > 8) { Status = "Attachments support eight levels."; return; }
        Attachments = Attachments.Add(new(++_nextId, parent, Mount, ItemPath) { Blades = blades, Skin = skin.Length == 0 ? Services.Preview.SkinResolver.Automatic : skin });
        RefreshItems(Attachments.Length);
    }

    public void ReplaceItem()
    {
        if (SelectedAttachment is not { } old || !AssetIndex.IsPreviewModel(ItemPath)) return;
        if (QuickSelected) { EquipmentPath = ItemPath; return; }
        Attachments = Attachments.SetItem(ItemIndex - 1, new(old.Id, old.Parent, old.Target, ItemPath));
        RefreshItems(ItemIndex);
    }

    public void RemoveItem()
    {
        if (SelectedAttachment is not { } old) return;
        if (QuickSelected) { DetachEquipment(); return; }
        RemoveBranch(old.Id);
        RefreshItems(0);
    }

    private void RemoveBranch(int id)
    {
        var removed = new HashSet<int> { id };
        foreach (var item in Attachments)
            if (removed.Contains(item.Parent)) removed.Add(item.Id);
        Attachments = Attachments.RemoveAll(a => removed.Contains(a.Id));
        Colours = Colours.RemoveRange(removed);
    }

    private void ClearAttachments()
    {
        _quick = null;
        this.RaiseAndSetIfChanged(ref _equipmentPath, "", nameof(EquipmentPath));
        Attachments = [];
        Colours = Colours.Clear();
        ItemIndex = 0;
        this.RaisePropertyChanged(nameof(ItemNames));
    }

    private bool _bypass;
    public bool Bypass { get => _bypass; set => this.RaiseAndSetIfChanged(ref _bypass, value); }
    public ImmutableDictionary<int, Vector4> Colours { get; private set; } = ImmutableDictionary<int, Vector4>.Empty;
    private int ColourId => SelectedAttachment?.Id ?? 0;
    private Vector4 Colour => Colours.GetValueOrDefault(ColourId, Vector4.One);
    public double Red { get => Colour.X * 255; set => SetChannel(0, value); }
    public double Green { get => Colour.Y * 255; set => SetChannel(1, value); }
    public double Blue { get => Colour.Z * 255; set => SetChannel(2, value); }
    public double Opacity { get => Colour.W * 255; set => SetChannel(3, value); }
    public IBrush Swatch => new SolidColorBrush(Color.FromArgb((byte)Opacity, (byte)Red, (byte)Green, (byte)Blue));
    private void SetChannel(int channel, double value)
    {
        var colour = Colour;
        colour[channel] = (float)Math.Round(Math.Clamp(value, 0, 255)) / 255;
        if (colour == Colour) return;
        Colours = Colours.SetItem(ColourId, colour);
        RefreshColour();
    }

    private void RefreshColour()
    {
        foreach (string property in new[] { nameof(Red), nameof(Green), nameof(Blue), nameof(Opacity), nameof(Swatch), nameof(Colours) })
            this.RaisePropertyChanged(property);
    }
}
