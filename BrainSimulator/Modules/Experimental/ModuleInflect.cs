using UKS.Agents;

namespace BrainSimulator.Modules;

/// <summary>
/// The desktop's host for the inflection agent (UKS/Agents/Language/Agent.Inflection.cs), which does all the
/// work: this gives it the app's UKS, and the dialog shows its reports.
/// </summary>
public sealed class ModuleInflect : ModuleBase
{
    private InflectionAgent agent;

    /// <summary>The agent, using the app's UKS; made on first use.</summary>
    public InflectionAgent Agent
    {
        get
        {
            if (agent is null) Start();
            return agent;
        }
    }

    public override void Fire() => Init();

    public override void Initialize() => Start();

    public override void UKSInitializedNotification() => Start();

    private void Start()
    {
        GetUKS();
        agent = new InflectionAgent(theUKS);
        agent.Initialize();
    }
}
