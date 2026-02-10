using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

public class SidebarViewModelTests
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly ITagRepository _tagRepository;
    private readonly IDialogService _dialogService;
    private readonly ISearchService _searchService;

    public SidebarViewModelTests()
    {
        _categoryRepository = Substitute.For<ICategoryRepository>();
        _tagRepository = Substitute.For<ITagRepository>();
        _dialogService = Substitute.For<IDialogService>();
        _searchService = Substitute.For<ISearchService>();
    }

    private SidebarViewModel CreateViewModel()
    {
        return new SidebarViewModel(_categoryRepository, _tagRepository, _dialogService, _searchService);
    }

    #region Constructor Tests

    [Fact]
    public void Constructor_InitializesEmptyCollections()
    {
        var vm = CreateViewModel();

        vm.Categories.Should().BeEmpty();
        vm.Tags.Should().BeEmpty();
        vm.SelectedCategory.Should().BeNull();
        vm.SelectedTag.Should().BeNull();
    }

    [Fact]
    public void DIConstructor_InitializesEmptyCollections()
    {
        var vm = CreateViewModel();

        vm.Categories.Should().BeEmpty();
        vm.Tags.Should().BeEmpty();
        vm.SelectedCategory.Should().BeNull();
        vm.SelectedTag.Should().BeNull();
    }

    #endregion

    #region LoadCategoriesAsync Tests

    [Fact]
    public async Task LoadCategoriesAsync_LoadsCategoriesFromRepository()
    {
        // Arrange
        var categories = new List<Category>
        {
            new() { Id = 1, Name = "风景" },
            new() { Id = 2, Name = "人物" },
            new() { Id = 3, Name = "美食" }
        };
        _categoryRepository.GetAllAsync().Returns(categories);
        var vm = CreateViewModel();

        // Act
        await vm.LoadCategoriesAsync();

        // Assert
        vm.Categories.Should().HaveCount(3);
        vm.Categories.Select(c => c.Name).Should().ContainInOrder("风景", "人物", "美食");
    }

    [Fact]
    public async Task LoadCategoriesAsync_WithEmptyRepository_SetsEmptyCollection()
    {
        // Arrange
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        var vm = CreateViewModel();

        // Act
        await vm.LoadCategoriesAsync();

        // Assert
        vm.Categories.Should().BeEmpty();
    }

    [Fact]
    public async Task LoadCategoriesAsync_WithMockedDependencies_DoesNotThrow()
    {
        // Arrange
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        var vm = CreateViewModel();

        // Act & Assert - should not throw with mocked repositories
        await vm.LoadCategoriesAsync();
        vm.Categories.Should().BeEmpty();
    }

    #endregion

    #region LoadTagsAsync Tests

    [Fact]
    public async Task LoadTagsAsync_LoadsTagsFromRepository()
    {
        // Arrange
        var tags = new List<Tag>
        {
            new() { Id = 1, Name = "自然" },
            new() { Id = 2, Name = "城市" }
        };
        _tagRepository.GetAllAsync().Returns(tags);
        var vm = CreateViewModel();

        // Act
        await vm.LoadTagsAsync();

        // Assert
        vm.Tags.Should().HaveCount(2);
        vm.Tags.Select(t => t.Name).Should().ContainInOrder("自然", "城市");
    }

    [Fact]
    public async Task LoadTagsAsync_WithEmptyRepository_SetsEmptyCollection()
    {
        // Arrange
        _tagRepository.GetAllAsync().Returns(new List<Tag>());
        var vm = CreateViewModel();

        // Act
        await vm.LoadTagsAsync();

        // Assert
        vm.Tags.Should().BeEmpty();
    }

    [Fact]
    public async Task LoadTagsAsync_WithMockedDependencies_DoesNotThrow()
    {
        // Arrange
        _tagRepository.GetAllAsync().Returns(new List<Tag>());
        var vm = CreateViewModel();

        // Act & Assert
        await vm.LoadTagsAsync();
        vm.Tags.Should().BeEmpty();
    }

    #endregion

    #region AddCategory Command Tests

    [Fact]
    public async Task AddCategoryCommand_CreatesNewCategoryWithDefaultName()
    {
        // Arrange
        _categoryRepository.AddAsync(Arg.Any<Category>()).Returns(callInfo =>
        {
            var cat = callInfo.Arg<Category>();
            cat.Id = 1;
            return cat;
        });
        _categoryRepository.GetAllAsync().Returns(new List<Category>
        {
            new() { Id = 1, Name = "新建分类" }
        });
        var vm = CreateViewModel();

        // Act
        await vm.AddCategoryCommand.ExecuteAsync(null);

        // Assert
        await _categoryRepository.Received(1).AddAsync(Arg.Is<Category>(c => c.Name == "新建分类"));
        await _categoryRepository.Received(1).GetAllAsync();
        vm.Categories.Should().HaveCount(1);
        vm.Categories[0].Name.Should().Be("新建分类");
    }

    [Fact]
    public async Task AddCategoryCommand_WithMockedDependencies_DoesNotThrow()
    {
        // Arrange
        _categoryRepository.AddAsync(Arg.Any<Category>()).Returns(callInfo =>
        {
            var cat = callInfo.Arg<Category>();
            cat.Id = 1;
            return cat;
        });
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        var vm = CreateViewModel();

        // Act & Assert - should not throw
        await vm.AddCategoryCommand.ExecuteAsync(null);
    }

    #endregion

    #region RenameCategory Command Tests

    [Fact]
    public async Task RenameCategoryCommand_UpdatesCategoryInRepository()
    {
        // Arrange
        var category = new Category { Id = 1, Name = "新名称" };
        _categoryRepository.GetAllAsync().Returns(new List<Category>
        {
            new() { Id = 1, Name = "新名称" }
        });
        _dialogService.ShowInputDialogAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns("新名称");
        var vm = CreateViewModel();

        // Act
        await vm.RenameCategoryCommand.ExecuteAsync(category);

        // Assert
        await _categoryRepository.Received(1).UpdateAsync(Arg.Is<Category>(c => c.Id == 1 && c.Name == "新名称"));
        await _categoryRepository.Received(1).GetAllAsync();
    }

    [Fact]
    public async Task RenameCategoryCommand_WithNull_DoesNotCallRepository()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        await vm.RenameCategoryCommand.ExecuteAsync(null!);

        // Assert
        await _categoryRepository.DidNotReceive().UpdateAsync(Arg.Any<Category>());
    }

    #endregion

    #region DeleteCategory Command Tests

    [Fact]
    public async Task DeleteCategoryCommand_DeletesCategoryFromRepository()
    {
        // Arrange
        var category = new Category { Id = 1, Name = "待删除" };
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        var vm = CreateViewModel();

        // Act
        await vm.DeleteCategoryCommand.ExecuteAsync(category);

        // Assert
        await _categoryRepository.Received(1).DeleteAsync(1);
        await _categoryRepository.Received(1).GetAllAsync();
        vm.Categories.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteCategoryCommand_WhenSelectedCategoryDeleted_ClearsSelection()
    {
        // Arrange
        var category = new Category { Id = 1, Name = "选中的分类" };
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        var vm = CreateViewModel();
        vm.SelectedCategory = category;

        // Act
        await vm.DeleteCategoryCommand.ExecuteAsync(category);

        // Assert
        vm.SelectedCategory.Should().BeNull();
    }

    [Fact]
    public async Task DeleteCategoryCommand_WhenDifferentCategoryDeleted_KeepsSelection()
    {
        // Arrange
        var selectedCategory = new Category { Id = 1, Name = "保留的分类" };
        var deletedCategory = new Category { Id = 2, Name = "删除的分类" };
        _categoryRepository.GetAllAsync().Returns(new List<Category>
        {
            new() { Id = 1, Name = "保留的分类" }
        });
        var vm = CreateViewModel();
        vm.SelectedCategory = selectedCategory;

        // Act
        await vm.DeleteCategoryCommand.ExecuteAsync(deletedCategory);

        // Assert
        vm.SelectedCategory.Should().NotBeNull();
        vm.SelectedCategory!.Id.Should().Be(1);
    }

    [Fact]
    public async Task DeleteCategoryCommand_WithNull_DoesNotCallRepository()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        await vm.DeleteCategoryCommand.ExecuteAsync(null!);

        // Assert
        await _categoryRepository.DidNotReceive().DeleteAsync(Arg.Any<int>());
    }

    #endregion

    #region Selection Changed Callback Tests

    [Fact]
    public void SelectedCategoryChanged_InvokesSelectionChangedCallback()
    {
        // Arrange
        var vm = CreateViewModel();
        var callbackInvoked = false;
        vm.SelectionChanged = () => callbackInvoked = true;

        // Act
        vm.SelectedCategory = new Category { Id = 1, Name = "Test" };

        // Assert
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void SelectedCategorySetToNull_InvokesSelectionChangedCallback()
    {
        // Arrange - "全部图片" means SelectedCategory is null (Requirement 4.6)
        var vm = CreateViewModel();
        vm.SelectedCategory = new Category { Id = 1, Name = "Test" };

        var callbackInvoked = false;
        vm.SelectionChanged = () => callbackInvoked = true;

        // Act - setting to null means "all images"
        vm.SelectedCategory = null;

        // Assert
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void SelectedTagChanged_InvokesSelectionChangedCallback()
    {
        // Arrange
        var vm = CreateViewModel();
        var callbackInvoked = false;
        vm.SelectionChanged = () => callbackInvoked = true;

        // Act
        vm.SelectedTag = new Tag { Id = 1, Name = "nature" };

        // Assert
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void SelectedTagSetToNull_InvokesSelectionChangedCallback()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.SelectedTag = new Tag { Id = 1, Name = "nature" };

        var callbackInvoked = false;
        vm.SelectionChanged = () => callbackInvoked = true;

        // Act
        vm.SelectedTag = null;

        // Assert
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void SelectionChanged_WithNoCallback_DoesNotThrow()
    {
        // Arrange
        var vm = CreateViewModel();
        // SelectionChanged is null by default

        // Act & Assert - should not throw
        vm.SelectedCategory = new Category { Id = 1, Name = "Test" };
        vm.SelectedTag = new Tag { Id = 1, Name = "test" };
    }

    [Fact]
    public void SelectionChanged_TracksMultipleChanges()
    {
        // Arrange
        var vm = CreateViewModel();
        var callbackCount = 0;
        vm.SelectionChanged = () => callbackCount++;

        // Act
        vm.SelectedCategory = new Category { Id = 1, Name = "Cat1" };
        vm.SelectedTag = new Tag { Id = 1, Name = "Tag1" };
        vm.SelectedCategory = new Category { Id = 2, Name = "Cat2" };

        // Assert
        callbackCount.Should().Be(3);
    }

    #endregion

    #region Property Change Notification Tests

    [Fact]
    public void SelectedCategory_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SidebarViewModel.SelectedCategory))
                propertyChanged = true;
        };

        vm.SelectedCategory = new Category { Id = 1, Name = "Test" };

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void SelectedTag_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SidebarViewModel.SelectedTag))
                propertyChanged = true;
        };

        vm.SelectedTag = new Tag { Id = 1, Name = "Test" };

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void Categories_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SidebarViewModel.Categories))
                propertyChanged = true;
        };

        vm.Categories = new System.Collections.ObjectModel.ObservableCollection<Category>();

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void Tags_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SidebarViewModel.Tags))
                propertyChanged = true;
        };

        vm.Tags = new System.Collections.ObjectModel.ObservableCollection<Tag>();

        propertyChanged.Should().BeTrue();
    }

    #endregion
}
