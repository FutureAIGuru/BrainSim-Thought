using UKS.Agents;

namespace BrainSimulator.Modules;

/// <summary>
/// The desktop's host for the language agent (UKS/Agents/Agent.Language.cs), which does all the work: this
/// gives it the app's UKS, and the dialog shows its answers and reports.
/// </summary>
public sealed class ModuleInterpret : ModuleBase
{
    private LanguageAgent agent;

    /// <summary>The agent, reading into the app's UKS; made on first use.</summary>
    public LanguageAgent Agent
    {
        get
        {
            if (agent is null) Start();
            return agent;
        }
    }

    public override void Fire() => Init();

    public override void Initialize() => Start();

    // Another network was loaded: nothing the old agent was waiting for applies to it.
    public override void UKSInitializedNotification() => Start();

    private void Start()
    {
        GetUKS();
        agent = new LanguageAgent(theUKS);
        agent.Initialize();
    }
}
