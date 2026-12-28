using System.Collections.Generic;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Lights up whatever each hand could grab right now, using the same golden outline PEAK gives things you look at.
/// PEAK only ever lights one thing, but there are two hands. Nothing lights up unless squeezing the grip would take it.
/// </summary>
public static class VRHighlight
{
    private static readonly List<IInteractible> Lit = new();
    private static readonly List<IInteractible> Wanted = new();

    public static void Tick(Character character)
    {
        Wanted.Clear();
        if (character && VRRig.InBody)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                IInteractible target = VRItems.CanPass(character, hand) ? character.data.currentItem
                    : VRBackpack.FindGlow(character, hand) ?? VRInteraction.TouchedBy(hand);
                if (target is Object thing && thing && !Wanted.Contains(target))
                    Wanted.Add(target);
            }
        }

        // PEAK lights whatever it's told about, which includes things that only the interact button can use.
        IInteractible pointedAt = GUIManager.instance ? GUIManager.instance.currentInteractable : null;
        bool light = !VRRig.InBody || pointedAt is ThornOnMe;
        if (light && pointedAt is Object pointed && pointed && !Wanted.Contains(pointedAt))
            Wanted.Add(pointedAt);
        else if (!light && !Lit.Contains(pointedAt))
            Lit.Add(pointedAt);

        foreach (IInteractible old in Lit)
        {
            if (old is Object thing && thing && !Wanted.Contains(old))
                old.HoverExit();
        }
        Lit.Clear();
        // Every frame, because PEAK switches off the one it was tracking when its attention moves to the other hand.
        foreach (IInteractible target in Wanted)
        {
            target.HoverEnter();
            Lit.Add(target);
        }
    }
}
