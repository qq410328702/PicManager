using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

/// <summary>
/// **Feature: image-manager-optimizations, Property 5: 搜索防抖取消正确性**
/// **Validates: Requirements 4.2**
///
/// For any sequence of N > 1 rapid search inputs, only the last input's search should
/// be executed. The previous N-1 inputs should be cancelled by the debounce mechanism.
/// This verifies that CancellationTokenSource + Task.Delay(300) correctly cancels
/// previous debounced searches when new input arrives rapidly.
/// </summary>
public class SearchDebounceCancellationPropertyTests
{
    /// <summary>
    /// Represents a generated sequence of rapid search inputs for property-based testing.
    /// </summary>
    public record RapidSearchSequence(List<string> SearchTerms);

    /// <summary>
    /// FsCheck Arbitrary for generating random sequences of 2-10 non-empty search strings.
    /// Each search term is a short alphanumeric string to simulate realistic user input.
    /// </summary>
    public static Arbitrary<RapidSearchSequence> RapidSearchSequenceArbitrary()
    {
        var searchTermGen = Gen.OneOf(
            Gen.Elements("sun", "beach", "mountain", "forest", "city", "cat", "dog", "photo", "test", "image",
                "sky", "river", "lake", "tree", "flower", "bird", "fish", "cloud", "rain", "snow"),
            from len in Gen.Choose(1, 8)
            from chars in Gen.Elements(
                'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j',
                'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't').ArrayOf(len)
            select new string(chars));

        var gen =
            from count in Gen.Choose(2, 10)
            from terms in searchTermGen.ListOf(count)
            // Ensure the last term is unique so we can distinguish it from intermediate terms
            let uniqueTerms = EnsureLastTermIsUnique(terms.ToList())
            select new RapidSearchSequence(uniqueTerms);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Ensures the last term in the list is unique by appending a suffix if needed.
    /// This guarantees we can verify that only the last search was executed.
    /// </summary>
    private static List<string> EnsureLastTermIsUnique(List<string> terms)
    {
        if (terms.Count < 2) return terms;

        var lastTerm = terms[^1];
        var otherTerms = terms.GetRange(0, terms.Count - 1);

        // If the last term appears in the other terms, make it unique
        if (otherTerms.Contains(lastTerm))
        {
            terms[^1] = lastTerm + "_final";
        }

        return terms;
    }

    /// <summary>
    /// Creates a MainViewModel with mock services for testing debounce behavior.
    /// The ISearchService mock records all SearchAsync calls for verification.
    /// </summary>
    private static (MainViewModel vm, ISearchService searchService, IImageRepository imageRepository) CreateTestViewModel()
    {
        var searchService = Substitute.For<ISearchService>();
        var imageRepository = Substitute.For<IImageRepository>();
        var dialogService = Substitute.For<IDialogService>();
        var fileDialogService = Substitute.For<IFileDialogService>();
        var imageImportService = Substitute.For<IImageImportService>();

        // Configure search service to return empty results for any search
        searchService.SearchAsync(Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(Task.FromResult(new List<ImageInfo>()));

        // Configure image repository to return empty results
        imageRepository.GetAllAsync()
            .Returns(Task.FromResult(new List<ImageInfo>()));

        var sidebar = new SidebarViewModel(
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>(),
            Substitute.For<IDialogService>(),
            Substitute.For<ISearchService>());
        var thumbnailGrid = new ThumbnailGridViewModel(
            Substitute.For<IThumbnailService>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        var imagePreview = new ImagePreviewViewModel(
            Substitute.For<ITagRepository>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<IDialogService>(),
            Substitute.For<ISearchService>());

        var vm = new MainViewModel(
            sidebar,
            thumbnailGrid,
            imagePreview,
            imageImportService,
            searchService,
            imageRepository,
            fileDialogService,
            dialogService);

        return (vm, searchService, imageRepository);
    }

    /// <summary>
    /// **Property 5: 搜索防抖取消正确性**
    /// **Validates: Requirements 4.2**
    ///
    /// For any sequence of N > 1 rapid search inputs (set without waiting for debounce),
    /// only the last input's search should be executed. The previous N-1 inputs should
    /// be cancelled by the CancellationTokenSource mechanism in OnSearchTextChanged.
    ///
    /// Test approach:
    /// 1. Rapidly set SearchText to each term in the sequence (no delay between them)
    /// 2. Wait for debounce to complete (>300ms)
    /// 3. Verify that SearchAsync was called only with the last search term
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchDebounceCancellationPropertyTests) })]
    public async Task RapidSearchInputs_OnlyLastSearch_ShouldBeExecuted(RapidSearchSequence sequence)
    {
        // Arrange
        var (vm, searchService, _) = CreateTestViewModel();
        var lastTerm = sequence.SearchTerms[^1];

        // Act: Rapidly set SearchText to each term without waiting for debounce
        // This simulates a user typing quickly - each keystroke cancels the previous debounce
        foreach (var term in sequence.SearchTerms)
        {
            vm.SearchText = term;
        }

        // Wait for the debounce delay to complete (300ms debounce + buffer)
        await Task.Delay(500);

        // Assert: Only the last search term should have been executed
        // The SearchAsync should have been called exactly once with the last term
        await searchService.Received(1).SearchAsync(
            Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<int?>());

        await searchService.Received(1).SearchAsync(
            lastTerm, null, null);

        // Verify that intermediate terms were NOT searched
        foreach (var intermediateTerm in sequence.SearchTerms.Take(sequence.SearchTerms.Count - 1))
        {
            // Skip if intermediate term happens to be the same as the last term
            if (intermediateTerm == lastTerm) continue;

            await searchService.DidNotReceive().SearchAsync(
                intermediateTerm, Arg.Any<int?>(), Arg.Any<int?>());
        }
    }
}
