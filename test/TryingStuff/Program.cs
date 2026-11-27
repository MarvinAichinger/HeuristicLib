using HEAL.HeuristicLib.Algorithms;
using HEAL.HeuristicLib.Random;
using HEAL.HeuristicLib.Encodings.Permutations;
using HEAL.HeuristicLib.Operators;
using HEAL.HeuristicLib.Problems.TravelingSalesman;

var instance = TsplibTspInstanceProvider.LoadData("berlin52.tsp", bestQuality: 7542);
var problem = new TravelingSalesmanProblem(instance.ToCoordinatesData());

const int seed = 42;
const int populationSize = 100;
const double mutationRate = 0.05;
const int tournamentSize = 3;
const int evaluationBudget = 50_000;
const double bestKnown = 7542;

var erx = new EdgeRecombinationCrossover();

var ga = GeneticAlgorithm.For(
    problem,
    crossover: erx,
    selector: TournamentSelector.For(problem, tournamentSize),
    populationSize: populationSize,
    mutationRate: mutationRate);

// maximumGenerations drives the generation-based compFactor adaptation (0→1 over 500 gens).
// maxSelectionPressure caps how many offspring can be tried per generation relative to population size.
var osga = OffspringSelectionGeneticAlgorithm.For(
    problem,
    crossover: erx,
    selector: TournamentSelector.For(problem, tournamentSize),
    populationSize: populationSize,
    mutationRate: mutationRate,
    maximumGenerations: 500);

Console.WriteLine($"Instance: {instance.Name}");
Console.WriteLine($"Budget  : {evaluationBudget:N0} evaluated candidates");
Console.WriteLine($"Optimal : {(int)bestKnown}");
Console.WriteLine();

// --- Standard GA ---
Console.WriteLine("=== Standard GA ===");

double gaBest = double.MaxValue;
int gaGenerations = 0;

await foreach (var state in ga.WithMaxEvaluatedCandidates(ga.Evaluator, evaluationBudget)
    .Stream(problem, RandomNumberGenerator.Create(seed)))
{
    gaGenerations++;
    var genBest = state.Population.EvaluatedCandidates.Min(c => c.ObjectiveVector[0]);
    if (genBest < gaBest) gaBest = genBest;
    if (gaGenerations % 50 == 0)
        Console.WriteLine($"  gen {gaGenerations,4}: best = {gaBest,8:F0}  (gap {(gaBest / bestKnown - 1) * 100:F1}%)");
}

Console.WriteLine($"  Final  : best = {gaBest,8:F0}  (gap {(gaBest / bestKnown - 1) * 100:F1}%)  [{gaGenerations} generations]");
Console.WriteLine();

// --- Offspring Selection GA ---
Console.WriteLine("=== Offspring Selection GA ===");

double osgaBest = double.MaxValue;
int osgaGenerations = 0;

await foreach (var state in osga.WithMaxEvaluatedCandidates(osga.Evaluator, evaluationBudget)
    .Stream(problem, RandomNumberGenerator.Create(seed)))
{
    osgaGenerations++;
    var genBest = state.Population.EvaluatedCandidates.Min(c => c.ObjectiveVector[0]);
    if (genBest < osgaBest) osgaBest = genBest;
    Console.WriteLine($"  gen {osgaGenerations,4}: best = {osgaBest,8:F0}  (gap {(osgaBest / bestKnown - 1) * 100:F1}%)");
}

Console.WriteLine($"  Final  : best = {osgaBest,8:F0}  (gap {(osgaBest / bestKnown - 1) * 100:F1}%)  [{osgaGenerations} generations]");
Console.WriteLine();

// --- Summary ---
Console.WriteLine("=== Comparison ===");
Console.WriteLine($"  GA  : {gaBest,8:F0}  gap {(gaBest / bestKnown - 1) * 100:F1}%  ({gaGenerations} generations, ~{gaGenerations * populationSize:N0} evaluations)");
Console.WriteLine($"  OSGA: {osgaBest,8:F0}  gap {(osgaBest / bestKnown - 1) * 100:F1}%  ({osgaGenerations - 1} real generations, terminated by selection pressure)");
Console.WriteLine();
Console.WriteLine("Note: OSGA stops when actualSelectionPressure >= maxSelectionPressure (self-termination).");
Console.WriteLine("      The evaluation budget was an upper bound; OSGA used far fewer evaluations.");
