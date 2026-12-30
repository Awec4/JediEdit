using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class FormClassListViewModel
{
    private void AttachSubclasses(FaDocument document, FormClassItemViewModel classItem)
    {
        var block = FindSubclassBlock(document, classItem.Slot);
        if (block == null)
        {
            return;
        }

        var existing = new List<(int Slot, FaKeyValueToken Token)>();
        foreach (var token in block.Children.OfType<FaKeyValueToken>())
        {
            if (TryParseNumberedKey(token.Key, _subclassPrefix, out int slot) &&
                existing.All(x => x.Slot != slot))
            {
                existing.Add((slot, token));
            }
        }

        foreach (var (slot, token) in existing.OrderBy(x => x.Slot))
        {
            classItem.Subclasses.Add(CreateSubclassItem(classItem, block, token, slot));
        }

        classItem.NotifySubclassCountChanged();
    }

    private FormSubclassItemViewModel CreateSubclassItem(
        FormClassItemViewModel classItem, FaBlockToken block, FaKeyValueToken token, int slot)
    {
        var (label, fieldTemplate) = GetSubclassSlotInfo(slot);
        return new FormSubclassItemViewModel(this, classItem, block, token, slot, label, fieldTemplate);
    }

    internal (string Label, FieldTemplate? Template) GetSubclassSlotInfo(int slot)
    {
        _subclassSlotTemplates.TryGetValue(slot, out var fieldTemplate);
        string label = !string.IsNullOrWhiteSpace(fieldTemplate?.Label)
            ? fieldTemplate!.Label
            : $"{DisplayPrefix(_subclassPrefix)} {slot.ToString(CultureInfo.InvariantCulture)}";
        return (label, fieldTemplate);
    }

    private FaBlockToken? FindSubclassBlock(FaDocument document, int classSlot)
    {
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            if (block.Key.StartsWith(_subclassBlockPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string remainder = block.Key[_subclassBlockPrefix.Length..];
                if (int.TryParse(remainder, NumberStyles.None, CultureInfo.InvariantCulture, out int suffix) &&
                    suffix == classSlot)
                {
                    return block;
                }
            }
        }

        return null;
    }

    private int? FindFirstMissingSubclassSlot(int classSlot)
    {
        if (!SupportsSubclasses || classSlot > _maxClassSlot)
        {
            return null;
        }

        var block = FindSubclassBlock(_file.Document, classSlot);
        var used = new HashSet<int>();
        if (block != null)
        {
            foreach (var token in block.Children.OfType<FaKeyValueToken>())
            {
                if (TryParseNumberedKey(token.Key, _subclassPrefix, out int slot))
                {
                    used.Add(slot);
                }
            }
        }

        for (int slot = 1; slot <= _maxSubclassSlot; slot++)
        {
            if (!used.Contains(slot))
            {
                return slot;
            }
        }

        return null;
    }

    private string SubclassKeyForSlot(int slot, string? preservePrefixFrom)
    {
        if (!string.IsNullOrEmpty(preservePrefixFrom))
        {
            var match = NumberedKeyRegex.Match(preservePrefixFrom);
            if (match.Success && !string.IsNullOrEmpty(match.Groups[1].Value))
            {
                return match.Groups[1].Value + slot.ToString(CultureInfo.InvariantCulture);
            }
        }

        if (_subclassSlotTemplates.TryGetValue(slot, out var field) &&
            TryParseNumberedKey(field.Field, _subclassPrefix, out int fieldSlot) &&
            fieldSlot == slot)
        {
            return field.Field;
        }

        return _subclassPrefix + slot.ToString(CultureInfo.InvariantCulture);
    }

    private bool IsSubclassQuoted(int slot) =>
        _subclassSlotTemplates.TryGetValue(slot, out var field)
            ? field.Quoted
            : _subclassTemplate?.Quoted ?? true;

    public FormSubclassItemViewModel? AddSubclass(FormClassItemViewModel? classItem)
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (classItem == null || !Classes.Contains(classItem))
        {
            return null;
        }

        int? slot = FindFirstMissingSubclassSlot(classItem.Slot);
        if (slot == null)
        {
            return null;
        }

        var document = _file.Document;
        var block = FindSubclassBlock(document, classItem.Slot) ??
                    CreateSubclassBlock(document, classItem.Slot);
        string key = SubclassKeyForSlot(slot.Value, preservePrefixFrom: null);
        document.SetValue(block.Key, key, string.Empty, IsSubclassQuoted(slot.Value), block);
        var token = block.Children.OfType<FaKeyValueToken>()
            .LastOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (token == null)
        {
            return null;
        }

        var item = CreateSubclassItem(classItem, block, token, slot.Value);
        classItem.InsertSubclassInOrder(item);
        classItem.NotifySubclassCountChanged();
        MarkDocumentChanged($"Add subclass to {classItem.Title}");
        return item;
    }

    public bool MoveSubclass(FormSubclassItemViewModel? subclass, FormClassItemViewModel? targetClass)
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (subclass == null || targetClass == null || subclass.Owner != this)
        {
            return false;
        }

        if (!Classes.Contains(targetClass))
        {
            return false;
        }

        var sourceClass = subclass.ParentClass;
        if (ReferenceEquals(sourceClass, targetClass) || !sourceClass.Subclasses.Contains(subclass))
        {
            return false;
        }

        int? newSlot = FindFirstMissingSubclassSlot(targetClass.Slot);
        if (newSlot == null)
        {
            return false;
        }

        var document = _file.Document;
        var sourceBlock = subclass.Block;
        var token = subclass.Token;
        string value = subclass.Value;
        bool valueEdited = !string.Equals(token.Value, value, StringComparison.Ordinal);
        if (valueEdited && value.Contains('"'))
        {
            subclass.SetError("Value cannot contain a double quote (\").");
            return false;
        }

        sourceBlock.RemoveChild(token);
        CleanupSubclassBlock(document, sourceBlock);

        var targetBlock = FindSubclassBlock(document, targetClass.Slot) ??
                          CreateSubclassBlock(document, targetClass.Slot);
        token.Key = SubclassKeyForSlot(newSlot.Value, preservePrefixFrom: token.Key);
        if (valueEdited)
        {
            token.SetValue(value, token.IsValueQuoted || IsSubclassQuoted(newSlot.Value));
        }

        document.AppendTo(targetBlock, token);

        sourceClass.Subclasses.Remove(subclass);
        sourceClass.NotifySubclassCountChanged();
        var (label, fieldTemplate) = GetSubclassSlotInfo(newSlot.Value);
        subclass.MoveTo(targetClass, targetBlock, newSlot.Value, token.Key, label, fieldTemplate);
        targetClass.InsertSubclassInOrder(subclass);
        targetClass.NotifySubclassCountChanged();
        MarkDocumentChanged($"Move subclass to {targetClass.Title}");
        return true;
    }

    public bool RemoveSubclass(FormSubclassItemViewModel? subclass)
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (subclass == null || subclass.Owner != this ||
            !subclass.ParentClass.Subclasses.Contains(subclass))
        {
            return false;
        }

        var document = _file.Document;
        var block = subclass.Block;
        block.RemoveChild(subclass.Token);
        CleanupSubclassBlock(document, block);
        subclass.ParentClass.Subclasses.Remove(subclass);
        subclass.ParentClass.NotifySubclassCountChanged();
        MarkDocumentChanged($"Remove subclass {subclass.Title}");
        return true;
    }

    private FaBlockToken CreateSubclassBlock(FaDocument document, int classSlot)
    {
        string key = _subclassBlockPrefix + classSlot.ToString(CultureInfo.InvariantCulture);
        var block = document.AddBlock(key);
        StyleBlockLikeSibling(document, block, _subclassBlockPrefix);
        return block;
    }

    private static void StyleBlockLikeSibling(FaDocument document, FaBlockToken block, string prefix)
    {
        var sibling = document.Tokens.OfType<FaBlockToken>()
            .LastOrDefault(b => !ReferenceEquals(b, block) &&
                                b.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (sibling == null)
        {
            return;
        }

        block.LeadingWhitespace = sibling.LeadingWhitespace;
        block.KeySeparator = sibling.KeySeparator;
        block.HeaderTrailingWhitespace = sibling.HeaderTrailingWhitespace;
        block.HeaderLineEnding = sibling.HeaderLineEnding;
        block.OpenGapRaw = sibling.OpenGapRaw;
        block.BraceLeadingWhitespace = sibling.BraceLeadingWhitespace;
        block.BraceSeparator = sibling.BraceSeparator;
        block.BraceOnSameLine = sibling.BraceOnSameLine;
        // The sibling's comment is about the sibling, and would keep this block alive when emptied.
        block.BraceTrailing = sibling.HasBraceComment ? string.Empty : sibling.BraceTrailing;
        block.BraceLineEnding = sibling.BraceLineEnding;
        block.CloseLeadingWhitespace = sibling.CloseLeadingWhitespace;
        block.CloseTrailing = sibling.CloseTrailing;
        block.CloseLineEnding = sibling.CloseLineEnding;
        block.IsClosed = sibling.IsClosed;
    }

    private static void CleanupSubclassBlock(FaDocument document, FaBlockToken block)
    {
        if (!HasMeaningfulContent(block))
        {
            document.RemoveBlock(block);
        }
    }

    private static bool HasMeaningfulContent(FaBlockToken block) =>
        block.HasBraceComment || block.Children.Any(t => t switch
        {
            FaBlankToken blank => !string.IsNullOrWhiteSpace(blank.Text),
            FaUnknownToken unknown => !string.IsNullOrWhiteSpace(unknown.Raw),
            _ => true
        });
}
