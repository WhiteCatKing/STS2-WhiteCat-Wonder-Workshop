namespace OppressiveCombatUI.Core;

/// <summary>Each module owns its hooks and must tolerate disposal after partial setup.</summary>
internal interface IUiModule : IDisposable
{
    void Attach(Action<string> disable);
}
