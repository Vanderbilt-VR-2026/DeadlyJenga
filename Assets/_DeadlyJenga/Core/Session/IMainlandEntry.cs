using UnityEngine;

namespace DeadlyJenga.Core
{
    public interface IMainlandEntry
    {
        void EnterMainland();
    }

    public interface IMainlandWarmup
    {
        bool Ready { get; }
    }

    public interface IMainlandLayout
    {
        int Seed { get; }
        int Count { get; }
        Transform Building(int id);
        Rect Footprint(int id);
        Vector3 Arrival { get; }
        bool Plotted { get; }
    }
}
