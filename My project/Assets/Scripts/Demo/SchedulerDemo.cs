using UnityEngine;
using Patr.Core;

/// <summary>
/// Attach to any GameObject and press Play: runs every strategy on the recon-gated Time-on-Target
/// scenario and prints the comparison table in the Console window.
/// Uses the calibrated statistical detector (fast); the replay viewer uses the real CV detector.
/// </summary>
public class SchedulerDemo : MonoBehaviour
{
    public int seeds = 20;
    public int channels = 4;
    public int strikers = 8;

    void Start()
    {
        SyncStrikeParams p = new SyncStrikeParams();
        p.Channels = channels;
        p.Strikers = strikers;
        Debug.Log(Experiment.CompareMissions(p, Experiment.DefaultStrategies(), seeds, new StatisticalDetector()));
    }
}
