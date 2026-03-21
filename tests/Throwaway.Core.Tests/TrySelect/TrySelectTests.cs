using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.TrySelect;

public class TrySelectTests
{
    public class Sync
    {
        [Fact]
        public void AllSuccess_ReturnsListOfValues()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => Result<int>.Success(x * 2));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().BeEquivalentTo(new[] { 2, 4, 6 });
        }

        [Fact]
        public void FirstFails_ReturnsFirstError()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => x == 1
                ? Result<int>.Failure("First error")
                : Result<int>.Success(x * 2));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public void MiddleFails_ReturnsMiddleError()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => x == 2
                ? Result<int>.Failure("Middle error")
                : Result<int>.Success(x * 2));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Middle error");
        }

        [Fact]
        public void LastFails_ReturnsLastError()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => x == 3
                ? Result<int>.Failure("Last error")
                : Result<int>.Success(x * 2));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Last error");
        }

        [Fact]
        public void EmptyCollection_ReturnsEmptySuccess()
        {
            var items = Enumerable.Empty<int>();

            var result = items.TrySelect(x => Result<int>.Success(x * 2));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().BeEmpty();
        }

        [Fact]
        public void LazyEnumeration_StopsAfterFailure()
        {
            var enumerated = 0;
            IEnumerable<int> GetItems()
            {
                enumerated++;
                yield return 1;
                enumerated++;
                yield return 2;
                // This will never be reached because item 2 fails
                enumerated++;
                yield return 3;
            }

            var result = GetItems().TrySelect(x =>
            {
                if (x == 2) return Result<int>.Failure("error");
                return Result<int>.Success(x);
            });

            result.IsFailure.Should().BeTrue();
            // Should only enumerate up to the failing item
            enumerated.Should().Be(2);
        }

        [Fact]
        public void WithIndex_ProvidesCorrectIndexes()
        {
            var items = new[] { "a", "b", "c" };
            var indexes = new List<int>();

            var result = items.TrySelect((item, index) =>
            {
                indexes.Add(index);
                return Result<string>.Success($"{index}:{item}");
            });

            result.IsSuccess.Should().BeTrue();
            indexes.Should().BeEquivalentTo(new[] { 0, 1, 2 });
            result.Value.Should().BeEquivalentTo(new[] { "0:a", "1:b", "2:c" });
        }

        [Fact]
        public void Traverse_Alias_WorksSameAsTrySelect()
        {
            var items = new[] { 1, 2, 3 };

            var result1 = items.TrySelect(x => Result<int>.Success(x * 2));
            var result2 = items.Traverse(x => Result<int>.Success(x * 2));

            result1.IsSuccess.Should().Be(result2.IsSuccess);
            if (result1.IsSuccess)
            {
                result1.Value.Should().BeEquivalentTo(result2.Value);
            }
        }
    }

    public class Async
    {
        [Fact]
        public async Task AllSuccess_ReturnsListOfValues()
        {
            var items = new[] { 1, 2, 3 };

            var result = await items.TrySelectAsync(async x =>
            {
                await Task.Delay(10);
                return Result<int>.Success(x * 2);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().BeEquivalentTo(new[] { 2, 4, 6 });
        }

        [Fact]
        public async Task FirstFails_ReturnsFirstError()
        {
            var items = new[] { 1, 2, 3 };

            var result = await items.TrySelectAsync(async x =>
            {
                await Task.Delay(10);
                return x == 1
                    ? Result<int>.Failure("First error")
                    : Result<int>.Success(x * 2);
            });

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public async Task MiddleFails_ReturnsMiddleError()
        {
            var items = new[] { 1, 2, 3 };

            var result = await items.TrySelectAsync(async x =>
            {
                await Task.Delay(10);
                return x == 2
                    ? Result<int>.Failure("Middle error")
                    : Result<int>.Success(x * 2);
            });

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Middle error");
        }

        [Fact]
        public async Task WithIndex_ProvidesCorrectIndexes()
        {
            var items = new[] { "a", "b", "c" };
            var indexes = new List<int>();

            var result = await items.TrySelectAsync(async (item, index) =>
            {
                await Task.Delay(10);
                indexes.Add(index);
                return Result<string>.Success($"{index}:{item}");
            });

            result.IsSuccess.Should().BeTrue();
            indexes.Should().BeEquivalentTo(new[] { 0, 1, 2 });
            result.Value.Should().BeEquivalentTo(new[] { "0:a", "1:b", "2:c" });
        }

        [Fact]
        public async Task TraverseAsync_Alias_WorksSameAsTrySelectAsync()
        {
            var items = new[] { 1, 2, 3 };

            var result1 = await items.TrySelectAsync(async x =>
            {
                await Task.Delay(10);
                return Result<int>.Success(x * 2);
            });

            var result2 = await items.TraverseAsync(async x =>
            {
                await Task.Delay(10);
                return Result<int>.Success(x * 2);
            });

            result1.IsSuccess.Should().Be(result2.IsSuccess);
            if (result1.IsSuccess)
            {
                result1.Value.Should().BeEquivalentTo(result2.Value);
            }
        }
    }

    public class ReturnTypes
    {
        [Fact]
        public void ReturnsReadOnlyList_NotList()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => Result<int>.Success(x * 2));

            result.Value.Should().BeAssignableTo<IReadOnlyList<int>>();
        }

        [Fact]
        public void ReadOnlyList_HasRandomAccess()
        {
            var items = new[] { 1, 2, 3 };

            var result = items.TrySelect(x => Result<int>.Success(x * 2));

            // Should be able to access by index without exception
            result.IsSuccess.Should().BeTrue();
            var second = result.Value![1];
            second.Should().Be(4);
        }
    }
}
