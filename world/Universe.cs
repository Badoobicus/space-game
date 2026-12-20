using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Universe : Node
{
    [Signal]
    public delegate void UniverseInitializedEventHandler();

    [Signal]
    public delegate void TimeChangedEventHandler(long year, double seconds);

    [Signal]
    public delegate void TimeWarpChangeEventHandler(double timeWarp);

    private UniverseTime _time;
    private int _timeWarpStep;
    private double _timeWarp;
    private bool _resetTime;
    private UniverseTime _targetWarpTime;

    private readonly List<IOrbitable> _orbitables = [];
    private readonly Dictionary<string, CelestialBody> _celestialBodiesById = [];
    private readonly Dictionary<string, Vessel> _vesselsById = [];
    private readonly HashSet<Vessel> _vesselsWithDirtyPatches = [];

    public override void _Ready()
    {
        List<CelestialBody> celestialBodies = CelestialBodyConfig.CreateCelestialBodies();

        foreach (var celestialBody in celestialBodies)
        {
            _celestialBodiesById.Add(celestialBody.CelestialBodyId, celestialBody);
            _orbitables.Add(celestialBody);
            celestialBody?.Orbit?.CenterBody?.OrbitingCelestialBodies?.Add(celestialBody);
        }

        List<Vessel> vessels = VesselConfig.CreateVessels(_celestialBodiesById);

        foreach (var vessel in vessels)
        {
            _vesselsById.Add(vessel.VesselId, vessel);
            _orbitables.Add(vessel);
        }

        if (!TrySimulateOrbitables(_time))
        {
            return;
        }

        EmitSignalUniverseInitialized();

        _time = UniverseTime.Zero;
        EmitSignalTimeChanged(_time.MajorUnits, _time.Seconds);

        _timeWarp = _CalculateTimeWarp(_timeWarpStep);
        EmitSignalTimeWarpChange(_timeWarp);
    }

    public override void _PhysicsProcess(double delta)
    {
        UniverseTime targetTime;

        if (_targetWarpTime > _time)
        {
            targetTime = _targetWarpTime;
            _targetWarpTime = UniverseTime.Zero;
        }
        else if (_resetTime)
        {
            targetTime = UniverseTime.Zero;
            _resetTime = false;
        }
        else
        {
            targetTime = _time.PlusSeconds(_timeWarp * delta);
        }

        if (TrySimulateOrbitables(targetTime))
        {
            EmitSignalTimeChanged(_time.MajorUnits, _time.Seconds);
        }
    }

    public override void _Input(InputEvent @event)
    {
        var timeWarpChanged = false;

        if (@event.IsActionPressed("time_warp_increase"))
        {
            _timeWarpStep++;
            timeWarpChanged = true;
        }
        else if (@event.IsActionPressed("time_warp_decrease"))
        {
            _timeWarpStep--;
            timeWarpChanged = true;
        }
        else if (@event.IsActionPressed("time_warp_reset"))
        {
            _timeWarpStep = 0;
            timeWarpChanged = true;
        }

        if (timeWarpChanged)
        {
            _timeWarp = _CalculateTimeWarp(_timeWarpStep);
            EmitSignalTimeWarpChange(_timeWarp);
        }
    }

    public CelestialBody GetCelestialBody(string celestialBodyId)
    {
        return _celestialBodiesById.GetValueOrDefault(celestialBodyId, null);
    }

    public List<CelestialBody> GetCelestialBodies()
    {
        return new(_celestialBodiesById.Values);
    }

    public Vessel GetVessel(string vesselId)
    {
        return _vesselsById.GetValueOrDefault(vesselId, null);
    }

    public List<Vessel> GetVessels()
    {
        return new(_vesselsById.Values);
    }

    public UniverseTime GetTime()
    {
        return _time;
    }

    public void ResetTime()
    {
        _resetTime = true;
    }

    public void SetTargetWarpTime(UniverseTime targetWarpTime)
    {
        if (
            targetWarpTime.MajorUnits > _time.MajorUnits
            || (
                targetWarpTime.MajorUnits == _time.MajorUnits
                && targetWarpTime.Seconds > _time.Seconds
            )
        )
        {
            _targetWarpTime = targetWarpTime;
        }
    }

    public List<Vessel> PopVesselsWithDirtyPatches()
    {
        var result = new List<Vessel>(_vesselsWithDirtyPatches);
        _vesselsWithDirtyPatches.Clear();
        return result;
    }

    private bool TrySimulateOrbitables(UniverseTime targetTime)
    {
        List<(Vessel Vessel, Trajectory Trajectory)> trajectoryUpdates = null;
        foreach (var vessel in _vesselsById.Values)
        {
            if (vessel.Orbit == null)
            {
                continue;
            }

            try
            {
                var trajectory = vessel.Trajectory == null
                    ? TrajectorySolver.SolveTrajectory(vessel.Orbit, targetTime)
                    : TrajectorySolver.ExtendTrajectory(vessel.Trajectory, targetTime);
                trajectory = trajectory.FilterActivePatches(targetTime);
                if (trajectory != vessel.Trajectory)
                {
                    trajectoryUpdates ??= [];
                    trajectoryUpdates.Add((vessel, trajectory));
                }
            }
            catch (InvalidOperationException ex)
            {
                GD.PushError($"Failed to solve trajectory for vessel {vessel.VesselId}: {ex}");
                return false;
            }
        }

        if (trajectoryUpdates != null)
        {
            foreach (var (vessel, trajectory) in trajectoryUpdates)
            {
                if (vessel.Trajectory == null || !trajectory.Patches.SequenceEqual(vessel.Trajectory.Patches))
                {
                    _vesselsWithDirtyPatches.Add(vessel);
                }

                vessel.Trajectory = trajectory;
                vessel.Orbit = trajectory.CurrentPatch.Orbit;
            }
        }

        bool shouldShiftEpoch = targetTime.MajorUnits != _time.MajorUnits;
        _time = targetTime;
        if (shouldShiftEpoch)
        {
            _ShiftEpoch();
        }

        foreach (var orbitable in _orbitables)
        {
            if (orbitable.Orbit == null)
            {
                continue;
            }

            var state = orbitable.Orbit.SolveStateAtTime(_time);
            orbitable.Position = state.Position;
            orbitable.Velocity = state.Velocity;
        }

        return true;
    }

    private void _ShiftEpoch()
    {
        foreach (var orbitable in _orbitables)
        {
            if (orbitable.Orbit == null)
            {
                continue;
            }

            if (orbitable is CelestialBody celestialBody)
            {
                celestialBody.Orbit = celestialBody.Orbit.WithTargetEpoch(_time);
            }
            else if (orbitable is Vessel vessel)
            {
                vessel.Trajectory = vessel.Trajectory.WithTargetEpoch(_time);
                vessel.Orbit = vessel.Trajectory.CurrentPatch.Orbit;
                _vesselsWithDirtyPatches.Add(vessel);
            }
        }
    }

    private double _CalculateTimeWarp(int timeWarpStep)
    {
        return Math.Pow(5, timeWarpStep);
    }
}
