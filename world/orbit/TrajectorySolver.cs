using System;
using System.Collections.Generic;

public class TrajectorySolver
{
    private class PatchSolverStep
    {
        public Patch Patch;
        public Orbit NextOrbit;
    }

    private class InterceptState
    {
        public StateVector State;
        public double DistanceToTarget;
        public double DistanceVelocityToTarget;
    }

    private const int TransitionBudget = 10;
    private const int SearchWindowBudget = 64;

    public static Trajectory SolveTrajectory(Orbit orbit, UniverseTime startTime)
    {
        var trajectory = new Trajectory([new Patch(orbit, startTime, endTime: null)], startTime);
        return ExtendTrajectory(trajectory, startTime);
    }

    public static Trajectory ExtendTrajectory(Trajectory trajectory, UniverseTime targetTime)
    {
        List<Patch> patches = null;
        UniverseTime predictedUntil = trajectory.PredictedUntil;
        int transitions = 0;
        int transitionsWithoutProgress = 0;

        for (int windowsSearched = 0; windowsSearched < SearchWindowBudget; windowsSearched++)
        {
            bool coversTargetTime = predictedUntil > targetTime;
            if (coversTargetTime && transitions >= TransitionBudget)
            {
                break;
            }

            Patch terminalPatch = patches == null ? trajectory.TerminalPatch : patches[^1];
            Orbit orbit = terminalPatch.Orbit;
            UniverseTime lookaheadStart = targetTime > terminalPatch.StartTime
                ? targetTime
                : terminalPatch.StartTime;

            bool isPeriodic = orbit.Period > 0;
            UniverseTime searchEnd;
            PatchSolverStep ejection;
            if (isPeriodic)
            {
                var desiredHorizon = lookaheadStart.PlusSeconds(orbit.Period);
                if (coversTargetTime && predictedUntil >= desiredHorizon)
                {
                    break;
                }

                var windowEnd = predictedUntil.PlusSeconds(orbit.Period);
                searchEnd = windowEnd < desiredHorizon ? windowEnd : desiredHorizon;
                ejection = _SolveSoiEjectionPatchStep(orbit, predictedUntil);
            }
            else
            {
                ejection = _SolveSoiEjectionPatchStep(orbit, predictedUntil)
                    ?? throw new NotSupportedException("Prediction requires a periodic orbit or an SOI exit.");
                searchEnd = ejection.Patch.EndTime.Value;
            }

            if (ejection != null && ejection.Patch.EndTime.Value > searchEnd)
            {
                ejection = null;
            }

            UniverseTime interceptEnd = ejection?.Patch.EndTime ?? searchEnd;
            PatchSolverStep step = _SolveInterceptPatchStep(orbit, predictedUntil, interceptEnd)
                ?? ejection;

            if (step == null)
            {
                if (searchEnd <= predictedUntil)
                {
                    throw new InvalidOperationException("Trajectory search did not advance time.");
                }

                predictedUntil = searchEnd;
                continue;
            }

            UniverseTime transitionTime = step.Patch.EndTime.Value;
            if (transitionTime < predictedUntil)
            {
                throw new InvalidOperationException("Trajectory transition precedes the search interval.");
            }

            transitionsWithoutProgress = transitionTime > predictedUntil
                ? 0
                : transitionsWithoutProgress + 1;
            if (transitionsWithoutProgress > TransitionBudget)
            {
                throw new InvalidOperationException("Repeated SOI transitions without advancing time.");
            }

            patches ??= new List<Patch>(trajectory.Patches);
            patches[^1] = new Patch(orbit, terminalPatch.StartTime, transitionTime);
            patches.Add(new Patch(step.NextOrbit, transitionTime, endTime: null));
            predictedUntil = transitionTime;
            transitions++;
        }

        if (predictedUntil <= targetTime)
        {
            throw new InvalidOperationException(
                $"Trajectory search exceeded its {SearchWindowBudget}-window budget before covering the requested time."
            );
        }

        if (patches == null && predictedUntil.Equals(trajectory.PredictedUntil))
        {
            return trajectory;
        }

        return new Trajectory(patches ?? new List<Patch>(trajectory.Patches), predictedUntil);
    }

    private static PatchSolverStep _SolveSoiEjectionPatchStep(Orbit orbit, UniverseTime startTime)
    {
        if (
            orbit.Apoapsis > 0 && orbit.Apoapsis <= orbit.CenterBody.SoiRadius
            || orbit.CenterBody.Orbit == null
        )
        {
            return null;
        }

        var timeAtSoi = orbit.SolveTimeAtRadius(orbit.CenterBody.SoiRadius);
        var timeAtPeriapsis = orbit.SolveTimeAtRadius(orbit.Periapsis);

        if (orbit.Apoapsis > 0)
        {
            var secondsFromPeriapsisToSoi = timeAtPeriapsis.SecondsUntil(timeAtSoi) % orbit.Period;

            if (secondsFromPeriapsisToSoi < 0)
            {
                secondsFromPeriapsisToSoi += orbit.Period;
            }

            if (secondsFromPeriapsisToSoi > orbit.Period / 2)
            {
                timeAtSoi = timeAtPeriapsis.PlusSeconds(orbit.Period - secondsFromPeriapsisToSoi);
            }

            timeAtSoi = timeAtSoi.PlusSeconds(
                orbit.Period * Math.Ceiling(-startTime.SecondsUntil(timeAtSoi) / orbit.Period)
            );
        }
        else
        {
            if (timeAtSoi.SecondsUntil(timeAtPeriapsis) > 0)
            {
                timeAtSoi = timeAtPeriapsis.PlusSeconds(timeAtSoi.SecondsUntil(timeAtPeriapsis));
            }
        }

        var state = orbit.SolveStateAtTime(timeAtSoi);
        var centerBodyState = orbit.CenterBody.Orbit.SolveStateAtTime(timeAtSoi);
        var newState = new StateVector(
            centerBodyState.Position + state.Position,
            centerBodyState.Velocity + state.Velocity
        );
        var newOrbit = Orbit.FromInitialState(
            orbit.CenterBody.Orbit.CenterBody,
            newState,
            timeAtSoi
        );

        return new PatchSolverStep
        {
            Patch = new Patch(orbit, startTime, timeAtSoi),
            NextOrbit = newOrbit,
        };
    }

    private static PatchSolverStep _SolveInterceptPatchStep(
        Orbit orbit,
        UniverseTime startTime,
        UniverseTime endTime
    )
    {
        UniverseTime? result = null;
        CelestialBody target = null;
        var celestialBodies = _DeterminePossibleInterceptTargets(orbit);

        foreach (var celestialBody in celestialBodies)
        {
            var time = _CalculateInterceptTime(orbit, celestialBody, startTime, endTime);

            if (result == null || time < result)
            {
                result = time;
                target = celestialBody;
            }
        }

        if (result is { } resultTime)
        {
            var state = orbit.SolveStateAtTime(resultTime);
            var targetState = target.Orbit.SolveStateAtTime(resultTime);
            var newState = new StateVector(
                state.Position - targetState.Position,
                state.Velocity - targetState.Velocity
            );
            var newOrbit = Orbit.FromInitialState(target, newState, resultTime);

            return new PatchSolverStep
            {
                Patch = new Patch(orbit, startTime, resultTime),
                NextOrbit = newOrbit,
            };
        }

        return null;
    }

    private static List<CelestialBody> _DeterminePossibleInterceptTargets(Orbit orbit)
    {
        List<CelestialBody> result = new();

        foreach (var celestialBody in orbit.CenterBody.OrbitingCelestialBodies)
        {
            if (
                orbit.Apoapsis >= celestialBody.Orbit.Periapsis - celestialBody.SoiRadius
                && orbit.Periapsis <= celestialBody.Orbit.Apoapsis + celestialBody.SoiRadius
            )
            {
                result.Add(celestialBody);
            }
        }

        return result;
    }

    private static UniverseTime? _CalculateInterceptTime(
        Orbit orbit,
        CelestialBody target,
        UniverseTime startTime,
        UniverseTime endTime
    )
    {
        if (orbit.Apoapsis < 0)
        {
            throw new NotImplementedException(
                "Intercept solver not yet implemented for non-elliptical orbits"
            );
        }

        UniverseTime? lastTime = null;
        InterceptState lastInterceptState = null;

        double duration = startTime.SecondsUntil(endTime);
        int resolution = Math.Max(1, (int)Math.Ceiling(32 * duration / orbit.Period));
        double boundaryTolerance = 1e-9 * target.SoiRadius;

        for (int i = 0; i <= resolution; i++)
        {
            var time = startTime.PlusSeconds(duration * ((double)i / resolution));
            InterceptState interceptState = _CalculateInterceptState(orbit, target.Orbit, time);

            if (i == 0)
            {
                bool insideSoi = interceptState.DistanceToTarget < target.SoiRadius - boundaryTolerance;
                bool enteringAtBoundary = interceptState.DistanceToTarget <= target.SoiRadius + boundaryTolerance
                    && interceptState.DistanceVelocityToTarget < 0;
                if (insideSoi || enteringAtBoundary)
                {
                    return startTime;
                }
            }

            if (
                lastTime.HasValue
                && lastInterceptState.DistanceToTarget > target.SoiRadius
                && lastInterceptState.DistanceVelocityToTarget < 0
                && (
                    interceptState.DistanceToTarget <= target.SoiRadius
                    || interceptState.DistanceVelocityToTarget > 0
                )
            )
            {
                var interceptTime = _NarrowInterceptTime(orbit, lastTime.Value, time, target);

                if (interceptTime.HasValue)
                {
                    return interceptTime;
                }
            }

            lastTime = time;
            lastInterceptState = interceptState;
        }

        return null;
    }

    private static UniverseTime? _NarrowInterceptTime(
        Orbit orbit,
        UniverseTime startTime,
        UniverseTime endTime,
        CelestialBody target
    )
    {
        UniverseTime lowerTime = startTime;
        InterceptState lowerInterceptState = _CalculateInterceptState(
            orbit,
            target.Orbit,
            lowerTime
        );

        UniverseTime upperTime = endTime;
        InterceptState upperInterceptState = _CalculateInterceptState(
            orbit,
            target.Orbit,
            upperTime
        );

        if (upperInterceptState.DistanceToTarget == target.SoiRadius
            && upperInterceptState.DistanceVelocityToTarget < 0)
        {
            return endTime;
        }

        int i = 0;

        while (
            lowerInterceptState.State.Position.DistanceTo(upperInterceptState.State.Position)
            > lowerInterceptState.DistanceToTarget - target.SoiRadius
        )
        {
            if (i >= 100)
            {
                throw new InvalidOperationException(
                    $"Intercept search for {target.CelestialBodyId} did not converge."
                );
            }

            var time = lowerTime.PlusSeconds(lowerTime.SecondsUntil(upperTime) / 2);

            if (Math.Abs(lowerTime.SecondsUntil(upperTime)) < 1e-8)
            {
                return time;
            }

            InterceptState interceptState = _CalculateInterceptState(orbit, target.Orbit, time);

            if (
                interceptState.DistanceToTarget <= target.SoiRadius
                || interceptState.DistanceVelocityToTarget > 0
            )
            {
                upperTime = time;
                upperInterceptState = interceptState;
            }
            else
            {
                lowerTime = time;
                lowerInterceptState = interceptState;
            }

            i++;
        }

        return null;
    }

    private static InterceptState _CalculateInterceptState(
        Orbit orbit,
        Orbit targetOrbit,
        UniverseTime time
    )
    {
        StateVector state = orbit.SolveStateAtTime(time);
        StateVector targetState = targetOrbit.SolveStateAtTime(time);

        Vector3d relPos = targetState.Position - state.Position;
        double distance = relPos.Length();
        Vector3d relVel = targetState.Velocity - state.Velocity;
        double distanceVel = relVel.Dot(relPos) / distance;

        return new InterceptState
        {
            State = state,
            DistanceToTarget = distance,
            DistanceVelocityToTarget = distanceVel,
        };
    }
}
