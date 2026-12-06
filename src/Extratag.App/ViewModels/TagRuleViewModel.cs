using CommunityToolkit.Mvvm.Input;
using Extratag.Core.Domain;

namespace Extratag.App.ViewModels;

/// <summary>Uma regra automática na lista do painel lateral.</summary>
public sealed partial class TagRuleViewModel(TagRule model, TagViewModel tag, Func<TagRuleViewModel, Task> delete)
{
    public TagRule Model { get; } = model;

    public TagViewModel Tag { get; } = tag;

    public string Pattern => Model.Pattern;

    [RelayCommand]
    private Task DeleteAsync() => delete(this);
}
