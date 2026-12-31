using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    private void BuildSections(FaDocument document)
    {
        List<FaToken>? headerScope = HeaderScope(document);
        if (headerScope == null)
        {
            return;
        }

        foreach (var sectionTemplate in _template.Sections)
        {
            var section = new FormSectionViewModel(sectionTemplate.Title);
            foreach (string fieldName in sectionTemplate.Fields)
            {
                if (!_template.ScalarFieldsByName.TryGetValue(fieldName, out var fieldTemplate))
                {
                    continue;
                }

                bool isTopLevel = !_template.IsBlockEntries &&
                    (_template.IsTopLevel || fieldTemplate.Type == "multilineString");
                List<FaToken>? scope = isTopLevel ? document.Tokens : headerScope;
                foreach (var created in FormFieldBinding.CreateFields(scope, fieldTemplate, _enums, _assets, isTopLevel, _changed,
                             _template.LastValueWinsFor(fieldTemplate)))
                {
                    HookField(created, section.Fields);
                    section.Fields.Add(created);
                }
            }

            if (_file.Extension == ".mbch" && section.Fields.Any(f => f.Key == "c_att_0"))
                section.Skills = SkillTableViewModel.Create(section, document, _power);
            PopulateRelatedFiles(section);

            if (section.Fields.Count > 0 ||
                section.RelatedFiles.Count > 0 ||
                section.RelatedSiegeFiles.Count > 0)
            {
                Sections.Add(section);
                AllTabs.Add(section);
            }
        }
    }

    private void BuildBlocks(FaDocument document)
    {
        foreach (var blockTemplate in _template.Fields.Where(f =>
                     (f.Type is "block" or "anonymousBlocks" or "repeatedBlocks") && IsForActiveGame(f)))
        {
            if (blockTemplate.Type == "anonymousBlocks")
            {
                int index = 0;
                foreach (var child in (HeaderScope(document) ?? []).OfType<FaBlockToken>().Where(b => b.IsAnonymous))
                {
                    AddTab(new FormBlockViewModel(_file, child, blockTemplate, _enums, _assets, _changed, ++index,
                        _template.LastValueWins));
                }
                continue;
            }

            if (blockTemplate.Type == "repeatedBlocks")
            {
                foreach (var (child, label) in TemplateBlocks.Repeated(document.Tokens, blockTemplate))
                {
                    AddTab(new FormBlockViewModel(_file, child, blockTemplate, _enums, _assets, _changed,
                        lastWins: _template.LastValueWins, title: label));
                }
                continue;
            }

            if (blockTemplate.HeaderValue != null)
            {
                if (HeaderScope(document) == null || _targetBlock == null) continue;
                // The game applies every block with this name in order, so the last one decides.
                var named = _targetBlock.Children.OfType<FaBlockToken>()
                                .LastOrDefault(b => TemplateBlocks.IsBlockOf(b, blockTemplate))
                            ?? new FaBlockToken
                            {
                                Key = blockTemplate.BlockName ?? blockTemplate.Field, HeaderValue = blockTemplate.HeaderValue
                            };
                AddTab(new FormBlockViewModel(_file, named, blockTemplate, _enums, _assets, _changed,
                    lastWins: _template.LastValueWins, parent: _targetBlock));
                continue;
            }

            string blockName = blockTemplate.BlockName ?? blockTemplate.Field;
            var block = document.Tokens
                .OfType<FaBlockToken>()
                .FirstOrDefault(b => b.Key.Equals(blockName, StringComparison.OrdinalIgnoreCase));
            bool optionalWeights = _file.Extension == ".jkb" && blockName == "BotWeaponWeights";
            if (block == null && !optionalWeights) continue;

            AddTab(new FormBlockViewModel(_file, block ?? new FaBlockToken { Key = blockName },
                blockTemplate, _enums, _assets, _changed, lastWins: _template.LastValueWins)
                { CreateOnEdit = block == null });

        }

        void AddTab(FormBlockViewModel vm)
        {
            foreach (var field in vm.Fields)
            {
                HookField(field, vm.Fields);
            }

            foreach (var field in vm.Groups.SelectMany(g => g.AllFields))
            {
                HookField(field);
            }

            foreach (var list in vm.BlockLists)
            {
                HookBlockList(list);
            }

            Blocks.Add(vm);
            AllTabs.Add(vm);
        }
    }

    private void BuildClassLists(FaDocument document)
    {
        foreach (var classTemplate in _template.Fields.Where(f => f.Type == "classList"))
        {
            var vm = new FormClassListViewModel(
                _file, classTemplate, _template, _assets, _changed, OpenClassInFormAsync);
            vm.DocumentChanged += OnClassListChanged;
            ClassList = vm;
            AllTabs.Add(vm);
        }
    }

    private void OnClassListChanged()
    {
        RefreshFileSummary();
        Preview?.Refresh(ClassList);
    }

    private void BuildPreview()
    {
        if (ClassList == null)
        {
            return;
        }

        Preview = new FormPreviewViewModel(new ClassIconResolver(_profile), OpenClassInFormAsync);
        Preview.Refresh(ClassList);
        AllTabs.Add(Preview);
    }

    private void BuildBlockLists(FaDocument document)
    {
        foreach (var blockList in _template.Fields.Where(f =>
                     f.Type == "blockList" && !f.HideInForm && IsForActiveGame(f)))
        {
            var vm = new FormBlockListViewModel(_file, blockList, _enums, _assets, _changed,
                lastWins: _template.LastValueWins);
            HookBlockList(vm);
            BlockLists.Add(vm);
            AllTabs.Add(vm);
        }
    }

    private void HookBlockList(FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            HookInstance(instance);
        }

        blockList.InstanceAdded += HookInstance;
    }

    private void HookInstance(FormBlockInstanceViewModel instance)
    {
        foreach (var field in instance.Fields)
        {
            HookField(field);
        }

        foreach (var child in instance.BlockLists)
        {
            HookBlockList(child);
        }
    }

    private void BuildRawBlockLists()
    {
        foreach (var rawBlockList in _template.Fields.Where(f => f.Type == "rawBlockList" && !f.HideInForm))
        {
            var vm = new FormRawBlockListViewModel(_file, rawBlockList);
            if (vm.Blocks.Count == 0)
            {
                continue;
            }

            RawBlockLists.Add(vm);
            AllTabs.Add(vm);
        }
    }
}
