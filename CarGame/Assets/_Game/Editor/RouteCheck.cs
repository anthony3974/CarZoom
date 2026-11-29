using System;
using System.Collections.Generic;
using CarGame.Core;
using CarGame.Traffic;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.EditorTools
{
    /// <summary>
    /// Is there a way through the traffic ahead that the player can actually drive? The traffic is
    /// predicted a few seconds forward, then every combination of steering and pedals is searched,
    /// using the player car's own handling.
    ///
    /// A route must: touch no car or barrier; stay among the lanes; never brake below 150 km/h (or below the starting
    /// speed, if that is lower); be up to pace in good time, so that queueing behind a wall of cars
    /// does not count; and end with room ahead.
    ///
    /// One instance per thread: it keeps its working arrays between calls.
    /// </summary>
    public class RouteCheck
    {
        /// <summary>How far ahead in time a route is searched.</summary>
        public const float Horizon = 7;
        /// <summary>How long each choice of controls is held, and the number of steps within it.</summary>
        const float Node = 0.2f;
        const int Substeps = 4;
        const float Sub = Node / Substeps;
        static readonly int Nodes = Mathf.RoundToInt(Horizon / Node);
        static readonly int Steps = Nodes * Substeps;

        /// <summary>The speed a route has to reach: the one a weaving driver is expected to average.</summary>
        public const float Pace = 130 / 3.6f;
        /// <summary>Up to this speed no braking may be needed.</summary>
        public const float NoBraking = 150 / 3.6f;
        /// <summary>Time after reaching pace could first be done by which it has to have been.</summary>
        const float PaceSlack = 3;
        /// <summary>Room a route keeps to other cars, beyond not touching them.</summary>
        const float SideMargin = 0.25f, EndMargin = 0.5f;
        /// <summary>The extra of each that a comfortable route keeps.</summary>
        const float SideComfort = 0.2f, EndComfort = 2.5f;
        float side = SideMargin, end = EndMargin;
        /// <summary>At the end there must be this long, and this far, before running into anything.</summary>
        const float EndTime = 1.5f, EndRoom = 3;
        /// <summary>
        /// A route's furthest from the centre line. The gap between an outer lane's car and the
        /// barrier fits a car with little to spare, and does not count as a way through.
        /// </summary>
        public static readonly float Edge = RoadModel.LaneX(RoadModel.Lanes - 1) + 1;
        /// <summary>Time a player who is outside that has to get back.</summary>
        const float EdgeGrace = 1.2f;
        /// <summary>How far behind the player the road check starts.</summary>
        public const float Setback = 25;
        const int MostStates = 600000;

        const float Width = 2 * RoadModel.CarHalfWidth, Length = 2 * RoadModel.CarHalfLength;

        public struct Result
        {
            public bool found;
            /// <summary>The controls that start the route, after any reaction time.</summary>
            public DriveControls first;
            /// <summary>States searched. The search gives up, finding nothing, at its limit.</summary>
            public int states;
            public bool gaveUp;
        }

        struct State
        {
            public float x, vx, v, s;
            public int node;
            public DriveControls first;
        }

        // Predicted traffic, [car * (Steps + 1) + step], distances measured from the search's origin.
        float[] carS = new float[0], carX = new float[0], carV = new float[0];
        // The margins kept to each car, sideways and end to end.
        float[] sides = new float[0], ends = new float[0];
        int cars;

        readonly Stack<State> open = new Stack<State>();
        readonly HashSet<long> seen = new HashSet<long>();
        static readonly float response = PlayerCar.Response(Sub);

        float floor, goal, outside;
        int deadline;

        /// <summary>
        /// A route from where the player is, as they are moving now. For the first moments of
        /// <paramref name="reaction"/> the car carries on as it was.
        /// </summary>
        public Result FromPlayer(DriveWorld world, float reaction = Node, float noBraking = NoBraking,
            bool comfort = false)
        {
            var player = world.player;
            side = SideMargin + (comfort ? SideComfort : 0);
            end = EndMargin + (comfort ? EndComfort : 0);
            Predict(world, player.s, -(Length + 1));
            Aim(player.v, noBraking);
            Begin();
            outside = Mathf.Max(Edge, Mathf.Abs(player.x));
            var state = new State { x = player.x, vx = player.vx, v = player.v };
            // A car already closer than the margins cannot be given them: a comfortable route falls
            // back to the usual ones, and a car inside those only has to be kept from touching.
            for (var i = 0; i < cars; i++)
            {
                var close = Overlaps(i, 0, state.x, 0, SideMargin, EndMargin);
                var near = Overlaps(i, 0, state.x, 0, side, end);
                sides[i] = close ? 0 : near ? SideMargin : side;
                ends[i] = close ? 0 : near ? EndMargin : end;
            }
            if (Hits(0, state.x, 0)) return new Result();
            var waits = Mathf.RoundToInt(reaction / Node);
            var holding = player.vx;
            for (var n = 0; n < waits; n++)
            {
                var reach = PlayerCar.Reach(state.v);
                var steer = reach > 0.01f ? Mathf.Clamp(holding / reach, -1, 1) : 0;
                if (!Advance(ref state, steer, 0)) return new Result();
            }
            open.Push(state);
            return Search(waits);
        }

        /// <summary>
        /// Whether the road itself is open here: a driver at pace, arriving from a little behind the
        /// player in whichever lane suits, can get through. The player's own position does not count,
        /// so this judges the traffic and not the driving.
        /// </summary>
        public Result Road(DriveWorld world, float noBraking = NoBraking)
        {
            var player = world.player;
            side = SideMargin;
            end = EndMargin;
            Predict(world, player.s - Setback, -0.1f);
            var speed = Mathf.Clamp(player.v, Pace, NoBraking);
            Aim(speed, noBraking);
            Begin();
            outside = Edge;
            for (var i = 0; i < cars; i++)
            {
                sides[i] = SideMargin;
                ends[i] = EndMargin;
            }
            for (var lane = 0; lane < RoadModel.Lanes; lane++)
            {
                var x = RoadModel.LaneX(lane);
                if (!Hits(0, x, 0)) open.Push(new State { x = x, v = speed });
            }
            return Search(0);
        }

        void Begin()
        {
            open.Clear();
            seen.Clear();
        }

        void Aim(float speed, float noBraking)
        {
            floor = Mathf.Min(speed, noBraking);
            // What full throttle can reach with two seconds to spare, if that is short of pace.
            var reached = -1f;
            var best = speed;
            for (var t = 0f; t < Horizon - 2; t += Sub)
            {
                best = PlayerCar.Speed(best, 1, 0, Sub);
                if (reached < 0 && best >= Pace) reached = t;
            }
            goal = Mathf.Min(Pace, best) - 0.5f;
            if (speed >= goal) reached = 0;
            else if (reached < 0) reached = Horizon - 2;
            deadline = Mathf.Min(Steps, Mathf.RoundToInt((reached + PaceSlack) / Sub));
        }

        /// <summary>
        /// Where each car will be: holding its speed unless it catches the car in front, and moving
        /// to the lane it is heading or indicating for.
        /// </summary>
        void Predict(DriveWorld world, double origin, float behind)
        {
            var traffic = world.traffic;
            var near = new List<TrafficCar>(traffic.Length);
            // Cars further back than this are following the player, and keeping off is their job.
            foreach (var car in traffic)
                if (car.s - origin > behind) near.Add(car);
            near.Sort((a, b) => b.s.CompareTo(a.s));
            cars = near.Count;
            var size = cars * (Steps + 1);
            if (carS.Length < size)
            {
                carS = new float[size];
                carX = new float[size];
                carV = new float[size];
            }
            if (sides.Length < cars)
            {
                sides = new float[cars];
                ends = new float[cars];
            }

            var vx = new float[cars];
            var shove = new float[cars];
            var signalling = new float[cars];
            var lane = new int[cars];
            for (var i = 0; i < cars; i++)
            {
                var car = near[i];
                var at = i * (Steps + 1);
                carS[at] = (float)(car.s - origin);
                carX[at] = car.x;
                carV[at] = car.v;
                vx[i] = car.vx;
                shove[i] = car.shove;
                signalling[i] = car.signalling;
                lane[i] = car.lane;
            }
            var fade = Mathf.Exp(-Sub / 0.45f);
            for (var k = 1; k <= Steps; k++)
            for (var i = 0; i < cars; i++) // front to back, so each leader has already moved
            {
                var at = i * (Steps + 1) + k;
                if (signalling[i] > 0)
                {
                    signalling[i] -= Sub;
                    if (signalling[i] <= 0) lane[i] = near[i].signalLane;
                }
                var v = carV[at - 1];
                var x = carX[at - 1];
                var most = Mathf.Min(1.8f, 0.35f * v);
                var target = Mathf.Clamp((RoadModel.LaneX(lane[i]) - x) * 1.6f, -most, most);
                vx[i] = Mathf.MoveTowards(vx[i], target, 4 * Sub);
                x += (vx[i] + shove[i]) * Sub;
                shove[i] *= fade;
                x = Mathf.Clamp(x, -RoadModel.Limit, RoadModel.Limit);
                var s = carS[at - 1] + v * Sub;
                for (var j = 0; j < i; j++)
                {
                    var ahead = j * (Steps + 1) + k;
                    if (Mathf.Abs(carX[ahead] - x) >= 2.1f || carS[ahead - 1] <= carS[at - 1]) continue;
                    if (carS[ahead] - s >= Length + 2) continue;
                    s = Mathf.Max(carS[at - 1], carS[ahead] - Length - 2);
                    v = Mathf.Min(v, carV[ahead]);
                }
                carS[at] = s;
                carX[at] = x;
                carV[at] = v;
            }
        }

        bool Overlaps(int car, int step, float x, float s, float side, float end)
        {
            var at = car * (Steps + 1) + step;
            return Mathf.Abs(carS[at] - s) < Length + end && Mathf.Abs(carX[at] - x) < Width + side;
        }

        bool Hits(int step, float x, float s)
        {
            if (Mathf.Abs(x) > (step * Sub < EdgeGrace ? outside : Edge) + 0.01f) return true;
            for (var i = 0; i < cars; i++)
                if (Overlaps(i, step, x, s, sides[i], ends[i])) return true;
            return false;
        }

        /// <summary>Drive one node. False if that hits something, or falls behind pace.</summary>
        bool Advance(ref State state, float steer, int pedal)
        {
            float x = state.x, vx = state.vx, v = state.v, s = state.s;
            for (var i = 1; i <= Substeps; i++)
            {
                if (pedal > 0) v = PlayerCar.Speed(v, 1, 0, Sub);
                else if (pedal < 0 && v > floor) v = Mathf.Max(floor, PlayerCar.Speed(v, 0, 1, Sub));
                var before = vx;
                vx += (steer * PlayerCar.Reach(v) - vx) * response;
                s += v * Sub;
                // The game takes smaller steps, so it moves a little less than the new speed would.
                x += (vx - (vx - before) * 0.4f) * Sub;
                var step = state.node * Substeps + i;
                if (Hits(step, x, s)) return false;
                if (step >= deadline && v < goal) return false;
            }
            state.x = x;
            state.vx = vx;
            state.v = v;
            state.s = s;
            state.node++;
            return true;
        }

        bool EndsClear(in State state)
        {
            for (var i = 0; i < cars; i++)
            {
                var at = i * (Steps + 1) + Steps;
                var ahead = carS[at] - state.s;
                if (ahead <= 0 || Mathf.Abs(carX[at] - state.x) >= Width + SideMargin) continue;
                if (ahead - Length < EndRoom + Mathf.Max(0, state.v - carV[at]) * EndTime) return false;
            }
            return true;
        }

        Result Search(int startNode)
        {
            var result = new Result();
            while (open.Count > 0)
            {
                var state = open.Pop();
                // Claimed when tried, so that of two alike states the more wanted one stands.
                if (!seen.Add(Key(state))) continue;
                if (state.node == Nodes)
                {
                    if (!EndsClear(state)) continue;
                    result.found = true;
                    result.first = state.first;
                    return result;
                }
                var behindPace = state.v < Pace;
                // Pushed from least to most wanted: the search tries the last one first.
                for (var p = 0; p < 3; p++)
                {
                    // Brake, then whichever of holding and accelerating suits the speed.
                    var pedal = p == 0 ? -1 : (p == 1) == behindPace ? 0 : 1;
                    if (pedal < 0 && state.v <= floor + 0.1f) continue;
                    for (var turn = 0; turn < 3; turn++)
                    {
                        var steer = turn == 0 ? -1 : turn == 1 ? 1 : 0;
                        var next = state;
                        if (!Advance(ref next, steer, pedal)) continue;
                        if (state.node == startNode)
                            next.first = new DriveControls
                            {
                                steer = steer,
                                throttle = pedal > 0 ? 1 : pedal < 0 ? 0 : PlayerCar.Holding(state.v),
                                brake = pedal < 0 ? 1 : 0,
                            };
                        open.Push(next);
                    }
                }
                if (seen.Count < MostStates) continue;
                result.gaveUp = true;
                break;
            }
            result.states = seen.Count;
            return result;
        }

        /// <summary>States this alike are treated as the same one.</summary>
        static long Key(in State state)
        {
            long key = state.node;
            key = key * 128 + (Mathf.RoundToInt(state.x / 0.3f) + 64);
            key = key * 64 + (Mathf.RoundToInt(state.vx / 0.6f) + 32);
            key = key * 4096 + (Mathf.RoundToInt(state.s / 1.5f) + 64);
            key = key * 128 + Mathf.RoundToInt(state.v / 0.75f);
            return key;
        }
    }
}
