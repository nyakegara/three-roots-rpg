using Game.Core.Combat;
using Game.Core.Combat.AI;

internal static class BattleSimulation
{
    // Одинаковая логика ходов для обоих исследований. Лимиты останавливают затяжные бои.
    public static void Run(Battle battle, int roundLimit, int actionLimit)
    {
        var ai = new BattleAi();
        for (var step = 0; step < actionLimit && !battle.IsFinished && battle.Round < roundLimit; step++)
        {
            if (battle.ActiveUnit is null) battle.StartRound();
            else ai.Step(battle);
        }
    }
}
