using System;
using System.Collections.Generic;
using System.Collections.Immutable;

public class Trajectory
{
    private readonly ImmutableArray<Patch> _patches;

    public ImmutableArray<Patch> Patches => _patches;
    public Patch CurrentPatch => _patches[0];
    public Patch TerminalPatch => _patches[^1];

    public UniverseTime PredictedUntil { get; }

    public Trajectory(ICollection<Patch> patches, UniverseTime predictedUntil)
    {
        if (patches == null || patches.Count == 0)
        {
            throw new ArgumentException("Patches cannot be null or empty.");
        }

        _patches = [.. patches];
        PredictedUntil = predictedUntil;
    }

    public Trajectory FilterActivePatches(UniverseTime time)
    {
        if (CurrentPatch.EndTime == null || time < CurrentPatch.EndTime)
        {
            return this;
        }

        List<Patch> patches = [];

        foreach (var patch in Patches)
        {
            if (patch.EndTime == null || patch.EndTime > time)
            {
                patches.Add(patch);
            }
        }

        return new Trajectory(patches, PredictedUntil);
    }

    public Trajectory WithTargetEpoch(UniverseTime targetEpoch)
    {
        List<Patch> patches = [];

        foreach (var patch in Patches)
        {
            patches.Add(
                new Patch(patch.Orbit.WithTargetEpoch(targetEpoch), patch.StartTime, patch.EndTime)
            );
        }

        return new Trajectory(patches, PredictedUntil);
    }
}
