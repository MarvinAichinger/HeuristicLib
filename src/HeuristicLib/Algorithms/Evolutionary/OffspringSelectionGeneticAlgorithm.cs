using System.ComponentModel;
using HEAL.HeuristicLib.Execution;
using HEAL.HeuristicLib.Objectives;
using HEAL.HeuristicLib.Operators;
using HEAL.HeuristicLib.Problems;
using HEAL.HeuristicLib.Random;
using HEAL.HeuristicLib.SearchSpaces;

namespace HEAL.HeuristicLib.Algorithms;

public record OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace, TProblem>
    : IterativeAlgorithm<GeneticAlgorithm<TCandidate, TSearchSpace, TProblem>, TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>
    where TSearchSpace : class, ISearchSpace<TCandidate>
    where TProblem : class, IProblem<TCandidate, TSearchSpace>
{
    public int PopulationSize { get; init; } = GeneticAlgorithmDefaults.PopulationSize;
    public required ICreator<TCandidate, TSearchSpace, TProblem> Creator { get; init; }
    public required ICrossover<TCandidate, TSearchSpace, TProblem> Crossover { get; init; }
    public required IMutator<TCandidate, TSearchSpace, TProblem> Mutator { get; init; }
    public ITerminator<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? Terminator { get; init; }
    public IEvaluator<TCandidate, TSearchSpace, TProblem> Evaluator { get; init; } = GeneticAlgorithmDefaults.Evaluator<TCandidate, TSearchSpace, TProblem>();
    public IRefiner<TCandidate, TSearchSpace, TProblem>? Refiner { get; init; }
    public double SuccessRatio { get; init; }
    public double MaxSelectionPressure { get; init; }
    public double ComparisonFactorLower { get; init; }
    public double ComparisonFactorUpper { get; init; }

    public int? MaximumGenerations { get; init; }
    public double MutationRate { get; init; } = GeneticAlgorithmDefaults.MutationRate;
    public ISelector<TCandidate, TSearchSpace, TProblem> Selector { get; init; } = GeneticAlgorithmDefaults.Selector<TCandidate, TSearchSpace, TProblem>();

    protected override IterativeAlgorithmInstance<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>> CreateExecutionInstance(
        ExecutionInstanceRegistry instanceRegistry,
        IInterceptorInstance<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? resolvedInterceptor)
    {
        var effectiveMutator = MutationRate >= 1.0 ? Mutator : Mutator.WithRate(MutationRate);
        return new Instance(resolvedInterceptor, instanceRegistry.Resolve(Evaluator), instanceRegistry.Resolve(Creator), instanceRegistry.Resolve(Crossover),
            instanceRegistry.Resolve(effectiveMutator), instanceRegistry.Resolve(Selector), instanceRegistry.ResolveOptional(Terminator),
            instanceRegistry.ResolveOptional(Refiner), PopulationSize, MaximumGenerations, SuccessRatio, MaxSelectionPressure, ComparisonFactorLower, ComparisonFactorUpper);
    }

    private sealed class Instance(
        IInterceptorInstance<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? interceptor,
        IEvaluatorInstance<TCandidate, TSearchSpace, TProblem> evaluator,
        ICreatorInstance<TCandidate, TSearchSpace, TProblem> creator,
        ICrossoverInstance<TCandidate, TSearchSpace, TProblem> crossover,
        IMutatorInstance<TCandidate, TSearchSpace, TProblem> mutator,
        ISelectorInstance<TCandidate, TSearchSpace, TProblem> selector,
        ITerminatorInstance<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? terminator,
        IRefinerInstance<TCandidate, TSearchSpace, TProblem>? refiner,
        int populationSize,
        int? maximumGenerations,
        double successRatio,
        double maxSelectionPressure,
        double comparisionFactorLower,
        double comparisionFactorUpper)
        : IterativeAlgorithmInstance<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>(interceptor)
    {

        private double compFactor = comparisionFactorLower;
        private double actualSelectionPressure = 1.0;
        private int generationIndex = 0;

        protected override bool HasCompleted(int yieldedStateCount, PopulationState<TCandidate>? previousState, TProblem problem)
        {
            return (actualSelectionPressure >= maxSelectionPressure) || (maximumGenerations is not null && yieldedStateCount >= maximumGenerations);
        }

        protected override bool IsTerminalState(PopulationState<TCandidate> state, int yieldedStateCount, PopulationState<TCandidate>? previousState, TProblem problem) =>
            terminator?.IsTerminalState(state, problem.SearchSpace, problem) == true;

        protected override PopulationState<TCandidate> ExecuteStep(PopulationState<TCandidate>? previousState, TProblem problem, IRandomNumberGenerator random)
        {
            if (previousState is null)
            {
                var initialSolutions = creator.Create(populationSize, random, problem.SearchSpace, problem);
                if (refiner is not null)
                {
                    initialSolutions = refiner.Refine(initialSolutions, random, problem.SearchSpace, problem);
                }

                var initialObjectiveVectors = evaluator.Evaluate(initialSolutions, random, problem.SearchSpace, problem);
                return Population.From(initialSolutions.ToEvaluated(initialObjectiveVectors)).ToPopulationState();
            }

            var population = previousState.Population.EvaluatedCandidates;
            var nextPopulation = new List<EvaluatedCandidate<TCandidate>>();
            var pool = new List<EvaluatedCandidate<TCandidate>>();

            while (nextPopulation.Count < populationSize * successRatio && nextPopulation.Count + pool.Count < populationSize * maxSelectionPressure)
            {
                var parents = selector.Select(population, problem.Objective, 2, random, problem.SearchSpace, problem);
                var parent1Eval = parents[0].ObjectiveVector[0];
                var parent2Eval = parents[1].ObjectiveVector[0];

                var offspringList = crossover.Cross(parents.Select(x => x.Candidate).ToList().ToParentPairs(), random, problem.SearchSpace, problem);
                offspringList = mutator.Mutate(offspringList, random, problem.SearchSpace, problem);
                if (refiner is not null)
                {
                    offspringList = refiner.Refine(offspringList, random, problem.SearchSpace, problem);
                }
                var offspring = offspringList.ToEvaluated(evaluator.Evaluate(offspringList, random, problem.SearchSpace, problem))[0];
                var offspringEval = offspring.ObjectiveVector[0];

                var direction = problem.Objective.Directions[0];
                (parent1Eval, parent2Eval) = ObjectiveValue.Compare(parent1Eval, parent2Eval, direction) < 0
                    ? (parent1Eval, parent2Eval) : (parent2Eval, parent1Eval);

                if (ObjectiveValue.Compare(offspringEval, parent2Eval + (parent1Eval - parent2Eval) * compFactor, direction) < 0)
                {
                    nextPopulation.Add(offspring);
                } else {
                    pool.Add(offspring);
                }
            }
            actualSelectionPressure = (nextPopulation.Count + pool.Count) / (double)population.Count;

            while (nextPopulation.Count < populationSize & pool.Count > 0)
            {
                var index = random.NextInt(pool.Count);
                nextPopulation.Add(pool[index]);
                pool.RemoveAt(index);
            }

            if (maximumGenerations is not null && maximumGenerations > 1)
            {
                compFactor = comparisionFactorLower + (comparisionFactorUpper - comparisionFactorLower) * (generationIndex / (double)(maximumGenerations - 1));
            }
            generationIndex++;
            return Population.From(nextPopulation).ToPopulationState();
        }
    }
}

public record OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace> : OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>
    where TSearchSpace : class, ISearchSpace<TCandidate>;

public record OffspringSelectionGeneticAlgorithm<TCandidate> : OffspringSelectionGeneticAlgorithm<TCandidate, ISearchSpace<TCandidate>>;

public static class OffspringSelectionGeneticAlgorithm
{
    public static OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace, TProblem> For<TProblem, TCandidate, TSearchSpace>(
        IProblemDefaults<TProblem, TCandidate, TSearchSpace> problem,
        ICreator<TCandidate, TSearchSpace, TProblem>? creator = null,
        ICrossover<TCandidate, TSearchSpace, TProblem>? crossover = null,
        IMutator<TCandidate, TSearchSpace, TProblem>? mutator = null,
        ISelector<TCandidate, TSearchSpace, TProblem>? selector = null,
        IEvaluator<TCandidate, TSearchSpace, TProblem>? evaluator = null,
        IRefiner<TCandidate, TSearchSpace, TProblem>? refiner = null,
        ITerminator<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? terminator = null,
        IInterceptor<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? interceptor = null,
        int populationSize = OffspringSelectionGeneticAlgorithmDefaults.PopulationSize,
        int? maximumGenerations = null,
        double mutationRate = OffspringSelectionGeneticAlgorithmDefaults.MutationRate,
        double successRatio = OffspringSelectionGeneticAlgorithmDefaults.SuccessRatio,
        double maxSelectionPressure = OffspringSelectionGeneticAlgorithmDefaults.MaxSelectionPressure,
        double comparisonFactorLower = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorLower,
        double comparisonFactorUpper = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorUpper)
        where TProblem : class,
                         IProblemDefaultCreator<TProblem, TCandidate, TSearchSpace>,
                         IProblemDefaultCrossover<TProblem, TCandidate, TSearchSpace>,
                         IProblemDefaultMutator<TProblem, TCandidate, TSearchSpace>
        where TSearchSpace : class, ISearchSpace<TCandidate>,
                             IEncodingDefaultCreator<TCandidate, TSearchSpace>,
                             IEncodingDefaultCrossover<TCandidate, TSearchSpace>,
                             IEncodingDefaultMutator<TCandidate, TSearchSpace>
    {
        var searchSpace = problem.SearchSpace;
        var self = problem as TProblem;

        return new()
        {
            Creator = creator ?? (self is null ? null : TProblem.CreateDefaultCreator(self)) ?? TSearchSpace.CreateDefaultCreator(searchSpace),
            Crossover = crossover ?? (self is null ? null : TProblem.CreateDefaultCrossover(self)) ?? TSearchSpace.CreateDefaultCrossover(searchSpace),
            Mutator = mutator ?? (self is null ? null : TProblem.CreateDefaultMutator(self)) ?? TSearchSpace.CreateDefaultMutator(searchSpace),
            Selector = selector ?? OffspringSelectionGeneticAlgorithmDefaults.Selector<TCandidate, TSearchSpace, TProblem>(),
            Evaluator = evaluator ?? OffspringSelectionGeneticAlgorithmDefaults.Evaluator<TCandidate, TSearchSpace, TProblem>(),
            Refiner = refiner,
            Terminator = terminator,
            Interceptor = interceptor,
            PopulationSize = populationSize,
            MaximumGenerations = maximumGenerations,
            MutationRate = mutationRate,
            SuccessRatio = successRatio,
            MaxSelectionPressure = maxSelectionPressure,
            ComparisonFactorLower = comparisonFactorLower,
            ComparisonFactorUpper = comparisonFactorUpper
        };
    }

    public static OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>> For<TCandidate, TSearchSpace>(
        IEncodingDefaults<TCandidate, TSearchSpace> searchSpace,
        ICreator<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? creator = null,
        ICrossover<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? crossover = null,
        IMutator<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? mutator = null,
        ISelector<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? selector = null,
        IEvaluator<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? evaluator = null,
        IRefiner<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>? refiner = null,
        ITerminator<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>, PopulationState<TCandidate>>? terminator = null,
        IInterceptor<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>, PopulationState<TCandidate>>? interceptor = null,
        int populationSize = OffspringSelectionGeneticAlgorithmDefaults.PopulationSize,
        int? maximumGenerations = null,
        double mutationRate = OffspringSelectionGeneticAlgorithmDefaults.MutationRate,
        double successRatio = OffspringSelectionGeneticAlgorithmDefaults.SuccessRatio,
        double maxSelectionPressure = OffspringSelectionGeneticAlgorithmDefaults.MaxSelectionPressure,
        double comparisonFactorLower = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorLower,
        double comparisonFactorUpper = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorUpper)
        where TSearchSpace : class, ISearchSpace<TCandidate>,
                             IEncodingDefaultCreator<TCandidate, TSearchSpace>,
                             IEncodingDefaultCrossover<TCandidate, TSearchSpace>,
                             IEncodingDefaultMutator<TCandidate, TSearchSpace>
    {
        var typedSearchSpace = (TSearchSpace)searchSpace;

        return new()
        {
            Creator = creator ?? TSearchSpace.CreateDefaultCreator(typedSearchSpace),
            Crossover = crossover ?? TSearchSpace.CreateDefaultCrossover(typedSearchSpace),
            Mutator = mutator ?? TSearchSpace.CreateDefaultMutator(typedSearchSpace),
            Selector = selector ?? OffspringSelectionGeneticAlgorithmDefaults.Selector<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>(),
            Evaluator = evaluator ?? OffspringSelectionGeneticAlgorithmDefaults.Evaluator<TCandidate, TSearchSpace, IProblem<TCandidate, TSearchSpace>>(),
            Refiner = refiner,
            Terminator = terminator,
            Interceptor = interceptor,
            PopulationSize = populationSize,
            MaximumGenerations = maximumGenerations,
            MutationRate = mutationRate,
            SuccessRatio = successRatio,
            MaxSelectionPressure = maxSelectionPressure,
            ComparisonFactorLower = comparisonFactorLower,
            ComparisonFactorUpper = comparisonFactorUpper
        };
    }

    public static OffspringSelectionGeneticAlgorithm<TCandidate, TSearchSpace, TProblem> Create<TCandidate, TSearchSpace, TProblem>(
        ICreator<TCandidate, TSearchSpace, TProblem> creator,
        ICrossover<TCandidate, TSearchSpace, TProblem> crossover,
        IMutator<TCandidate, TSearchSpace, TProblem> mutator,
        ISelector<TCandidate, TSearchSpace, TProblem>? selector = null,
        IEvaluator<TCandidate, TSearchSpace, TProblem>? evaluator = null,
        IRefiner<TCandidate, TSearchSpace, TProblem>? refiner = null,
        ITerminator<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? terminator = null,
        IInterceptor<TCandidate, TSearchSpace, TProblem, PopulationState<TCandidate>>? interceptor = null,
        int populationSize = OffspringSelectionGeneticAlgorithmDefaults.PopulationSize,
        int? maximumGenerations = null,
        double mutationRate = OffspringSelectionGeneticAlgorithmDefaults.MutationRate,
        double successRatio = OffspringSelectionGeneticAlgorithmDefaults.SuccessRatio,
        double maxSelectionPressure = OffspringSelectionGeneticAlgorithmDefaults.MaxSelectionPressure,
        double comparisonFactorLower = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorLower,
        double comparisonFactorUpper = OffspringSelectionGeneticAlgorithmDefaults.ComparisonFactorUpper)
        where TSearchSpace : class, ISearchSpace<TCandidate>
        where TProblem : class, IProblem<TCandidate, TSearchSpace> =>
        new()
        {
            Creator = creator,
            Crossover = crossover,
            Mutator = mutator,
            Selector = selector ?? OffspringSelectionGeneticAlgorithmDefaults.Selector<TCandidate, TSearchSpace, TProblem>(),
            Evaluator = evaluator ?? OffspringSelectionGeneticAlgorithmDefaults.Evaluator<TCandidate, TSearchSpace, TProblem>(),
            Refiner = refiner,
            Terminator = terminator,
            Interceptor = interceptor,
            PopulationSize = populationSize,
            MaximumGenerations = maximumGenerations,
            MutationRate = mutationRate,
            SuccessRatio = successRatio,
            MaxSelectionPressure = maxSelectionPressure,
            ComparisonFactorLower = comparisonFactorLower,
            ComparisonFactorUpper = comparisonFactorUpper
        };

}
