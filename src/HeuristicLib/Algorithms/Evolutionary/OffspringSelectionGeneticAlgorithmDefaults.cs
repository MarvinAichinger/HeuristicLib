using System;
using System.Collections.Generic;
using System.Text;
using HEAL.HeuristicLib.Operators;
using HEAL.HeuristicLib.Problems;
using HEAL.HeuristicLib.SearchSpaces;

namespace HEAL.HeuristicLib.Algorithms;

public static class OffspringSelectionGeneticAlgorithmDefaults
{
    public const int PopulationSize = 100;

    public const double MutationRate = 0.1;
    public const double SuccessRatio = 1.0;
    public const double MaxSelectionPressure = 100.0;
    public const double ComparisonFactorLower = 0.0;
    public const double ComparisonFactorUpper = 1.0;

    public const int TournamentSize = 2;

    public static ISelector<TCandidate, TSearchSpace, TProblem> Selector<TCandidate, TSearchSpace, TProblem>()
        where TSearchSpace : class, ISearchSpace<TCandidate>
        where TProblem : class, IProblem<TCandidate, TSearchSpace> =>
        new TournamentSelector<TCandidate>(TournamentSize);

    public static IEvaluator<TCandidate, TSearchSpace, TProblem> Evaluator<TCandidate, TSearchSpace, TProblem>()
        where TSearchSpace : class, ISearchSpace<TCandidate>
        where TProblem : class, IProblem<TCandidate, TSearchSpace> =>
        new ProblemEvaluator<TCandidate, TSearchSpace, TProblem>();
}
