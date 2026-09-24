using UnityEngine;

public class OrcDyingState : IOrcState
{
    private OrcFSM orc;

    public OrcDyingState(OrcFSM orc)
    {
        this.orc = orc;
    }

    public void Enter()
    {
        if (orc.animator) orc.animator.CrossFade("Dying", 0.1f);

        // Отключаем коллайдеры при необходимости
        Collider col = orc.GetComponent<Collider>();
        if (col != null) col.enabled = false;
    }

    public void Update() { }

    public void Exit() { }
}