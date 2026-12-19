/*
- Brain Simulator Thought
 *
- Copyright (c) 2026 Charles Simon
 *
- This file is part of Brain Simulator Thought and is licensed under
- the MIT License. You may use, copy, modify, merge, publish, distribute,
- sublicense, and/or sell copies of this software under the terms of
- the MIT License.
 *
- See the LICENSE file in the project root for full license information.
 */

#nullable enable

using Xunit;

namespace UKS.Tests;

public class HasInheritanceTests
{
    [Fact]
    public void HasDoesNotInheritPartAttributesOntoWhole()
    {
        UKS store = new();
        store.CreateInitialStructure();

        store.AddStatement("dog", "is-a", "animal");
        store.AddStatement("animal", "is", "alive");
        store.AddStatement("dog", "has", "leg");
        store.AddStatement("leg", "has", "paw");
        store.AddStatement("paw", "is", "tough");

        IReadOnlyList<Link> dogAttributes = store.GetAttributes("dog");

        Assert.Contains(dogAttributes, l => l.LinkType?.Label == "is" && l.To?.Label == "alive");
        Assert.Contains(dogAttributes, l => l.LinkType?.Label == "has" && l.To?.Label == "leg");
        Assert.DoesNotContain(dogAttributes, l => l.LinkType?.Label == "is" && l.To?.Label == "tough");
    }
}