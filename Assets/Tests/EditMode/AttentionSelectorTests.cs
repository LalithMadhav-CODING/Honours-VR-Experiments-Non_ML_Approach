using System.Collections.Generic;
using NUnit.Framework;

/// <summary>AttentionSelector: threshold, dwell, hysteresis, cooldown, release, smoothing.</summary>
public class AttentionSelectorTests
{
    private sealed class Obj
    {
        public readonly string Name;
        public Obj(string name) { Name = name; }
        public override string ToString() => Name;
    }

    private readonly Obj a = new Obj("A"), b = new Obj("B");
    private AttentionSelector<Obj> sel;
    private double t;
    private const float Dt = 0.02f;

    [SetUp]
    public void SetUp()
    {
        sel = new AttentionSelector<Obj>
        {
            Smoothing = 0f, Threshold = 0.25f, MinimumDwell = 0.1f, SwitchMargin = 0.1f, Cooldown = 0.3f, ReleaseSeconds = 0.2f,
        };
        t = 0;
    }

    /// <summary>Runs the selector for some seconds with fixed scores; returns the changes seen.</summary>
    private List<SelectionChange> Run(float seconds, float scoreA, float scoreB)
    {
        var changes = new List<SelectionChange>();
        int frames = UnityEngine.Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++)
        {
            t += Dt;
            SelectionChange c = sel.Update(new[] { a, b }, new[] { scoreA, scoreB }, Dt, t);
            if (c != SelectionChange.None) changes.Add(c);
        }
        return changes;
    }

    [Test]
    public void BelowThreshold_NothingSelected()
    {
        Run(1f, 0.2f, 0.1f);
        Assert.IsNull(sel.Current);
        Assert.AreEqual(a, sel.Best);
    }

    [Test]
    public void AboveThreshold_SelectedOnlyAfterMinimumDwell()
    {
        Run(0.06f, 0.8f, 0f);
        Assert.IsNull(sel.Current, "not yet");
        Assert.AreEqual(a, sel.Candidate);
        var changes = Run(0.1f, 0.8f, 0f);
        Assert.AreEqual(a, sel.Current);
        CollectionAssert.AreEqual(new[] { SelectionChange.Selected }, changes);
        Assert.AreEqual(0.8f, sel.CurrentScore, 1e-5f);
    }

    [Test]
    public void SmallLead_DoesNotSwitch_Hysteresis()
    {
        Run(0.5f, 0.6f, 0.2f);
        Assert.AreEqual(a, sel.Current);
        Run(1f, 0.6f, 0.65f); // B leads, but by less than the margin
        Assert.AreEqual(a, sel.Current);
        var changes = Run(0.5f, 0.6f, 0.75f);
        Assert.AreEqual(b, sel.Current);
        Assert.AreEqual(a, sel.Previous);
        CollectionAssert.AreEqual(new[] { SelectionChange.Switched }, changes);
    }

    [Test]
    public void BriefLead_ShorterThanDwell_DoesNotSwitch()
    {
        Run(0.5f, 0.6f, 0.2f);
        Run(0.06f, 0.6f, 0.9f);
        Run(0.2f, 0.6f, 0.2f);
        Assert.AreEqual(a, sel.Current, "a glance shorter than the dwell");
    }

    [Test]
    public void Cooldown_BlocksAnImmediateSecondSwitch()
    {
        Run(0.5f, 0.8f, 0f);
        while (sel.Current != b && t < 2) Run(Dt, 0f, 0.8f);
        Assert.AreEqual(b, sel.Current);
        // Straight back to A: dwell passes after 0.1 s but the cooldown (0.3 s from the switch) must pass too.
        double switchedAt = t;
        Run(0.14f, 0.8f, 0f);
        Assert.AreEqual(b, sel.Current, "cooling down");
        while (sel.Current != a && t < switchedAt + 2) Run(Dt, 0.8f, 0f);
        Assert.AreEqual(a, sel.Current);
        Assert.GreaterOrEqual(t - switchedAt, 0.3 - 1e-6);
    }

    [Test]
    public void BelowThresholdForReleaseTime_Released()
    {
        Run(0.5f, 0.8f, 0f);
        Run(0.1f, 0.1f, 0f);
        Assert.AreEqual(a, sel.Current, "short dip");
        var changes = Run(0.2f, 0.1f, 0f);
        Assert.IsNull(sel.Current);
        CollectionAssert.AreEqual(new[] { SelectionChange.Released }, changes);
    }

    [Test]
    public void RemovedTarget_IsReleased()
    {
        Run(0.5f, 0.8f, 0f);
        t += Dt;
        SelectionChange c = sel.Update(new[] { b }, new[] { 0.1f }, Dt, t);
        Assert.AreEqual(SelectionChange.Released, c);
        Assert.IsNull(sel.Current);
        Assert.AreEqual(0f, sel.Smoothed(a));
    }

    [Test]
    public void Smoothing_FollowsAnExponential()
    {
        sel.Smoothing = 0.1f;
        t += Dt;
        sel.Update(new[] { a }, new[] { 0f }, Dt, t); // first value is taken as is
        Assert.AreEqual(0f, sel.Smoothed(a));
        int frames = 5; // 0.1 s = one time constant
        for (int i = 0; i < frames; i++)
        {
            t += Dt;
            sel.Update(new[] { a }, new[] { 1f }, Dt, t);
        }
        Assert.AreEqual(1f - UnityEngine.Mathf.Exp(-1f), sel.Smoothed(a), 1e-3f);
    }
}
