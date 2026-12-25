namespace Jarvis;

public sealed class StateMachine
{
    readonly object sync=new();
    Phase state=Phase.Apagado;
    public Phase State{get{lock(sync)return state;}}
    public event Action<Phase,string>? Changed;
    static bool Allows(Phase before,Phase after)
    {
        if(after==before||after is Phase.Error or Phase.Apagado or Phase.Espera or Phase.SinMicrofono)return true;
        return before switch
        {
            Phase.Apagado=>false,
            Phase.Espera or Phase.SinMicrofono or Phase.Error=>after is Phase.Activando or Phase.Escuchando or Phase.Procesando or Phase.Hablando or Phase.Ejecutando,
            Phase.Activando=>after is Phase.Hablando or Phase.Escuchando or Phase.Procesando,
            Phase.Escuchando=>after is Phase.Procesando,
            Phase.Procesando or Phase.Ejecutando=>after is Phase.Procesando or Phase.Ejecutando or Phase.Hablando,
            Phase.Hablando=>after is Phase.Escuchando or Phase.Procesando or Phase.Ejecutando,
            _=>false
        };
    }
    public void Go(Phase next,string caption="")
    {
        lock(sync)
        {
            if(!Allows(state,next))throw new InvalidOperationException($"Transición no válida ({state} → {next}).");
            state=next;
        }
        Changed?.Invoke(next,caption);
    }
}
