using System;
using System.Collections.Generic;
using System.Linq;

namespace Mnema.Models.GenericForms;

internal static class FormFieldOrder
{
    public static List<T> Sort<T>(IReadOnlyList<T> items, Func<T, string> name, Func<T, FormFieldAttribute> attribute)
    {
        var names = items.Select(name).ToHashSet();
        foreach (var item in items)
        {
            var (before, after) = (attribute(item).Before, attribute(item).After);
            if (before != null && after != null)
                throw new InvalidOperationException($"{name(item)} can't have both Before and After");

            var target = before ?? after;
            if (target != null && !names.Contains(target))
                throw new InvalidOperationException($"{name(item)} is placed next to {target}, which is not a field of the form");
        }

        var beforeItems = items.Where(i => attribute(i).Before != null).ToLookup(i => attribute(i).Before);
        var afterItems = items.Where(i => attribute(i).After != null).ToLookup(i => attribute(i).After);
        var sorted = new List<T>(items.Count);

        foreach (var item in items.Where(i => attribute(i).Before == null && attribute(i).After == null))
        {
            Add(item);
        }

        if (sorted.Count != items.Count)
        {
            var added = sorted.Select(name).ToHashSet();
            throw new InvalidOperationException(
                $"Fields are placed next to each other in a loop: {string.Join(", ", items.Select(name).Where(n => !added.Contains(n)))}");
        }

        return sorted;

        void Add(T item)
        {
            foreach (var before in beforeItems[name(item)])
            {
                Add(before);
            }

            sorted.Add(item);

            foreach (var after in afterItems[name(item)])
            {
                Add(after);
            }
        }
    }
}
