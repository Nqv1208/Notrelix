using FluentAssertions;
using Notrelix.Domain.Documents.Blocks;

namespace Notrelix.Domain.Tests.Documents;

/// <summary>The plain words body search matches (UC-DCT-G07), kept in step with the content.</summary>
public class BlockSearchTextTests
{
    private static BlockContent Content(string json) => BlockContent.Create(JsonValue.Create(json));

    private static Block NewBlock(string json) => Block.CreateRoot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BlockType.Text,
        Content(json), FractionalIndex.Create("a0"), Guid.NewGuid(), DateTimeOffset.UtcNow);

    [Fact]
    public void Of_JoinsTheRunsOfOneParagraphAsWritten_AndLeavesTaskTokensOut()
    {
        var text = BlockSearchText.Of(Content(
            "{\"v\":1,\"runs\":[{\"text\":\"Hoá \",\"marks\":[]},{\"text\":\"đơn\",\"marks\":[{\"type\":\"bold\"}]},{\"text\":\" xem [[task:abc-1]] ngay\",\"marks\":[]}]}"));

        text.Should().Be("Hoá đơn xem ngay");
    }

    [Fact]
    public void Of_PartsSeparateGroups_SuchAsTableCells_WithASpace()
    {
        var text = BlockSearchText.Of(Content(
            "{\"rows\":[[{\"runs\":[{\"text\":\"Tên\"}]},{\"runs\":[{\"text\":\"Lương\"}]}]]}"));

        text.Should().Be("Tên Lương");
    }

    [Fact]
    public void ABlock_KeepsItsSearchText_OnCreate_AndWhenItsContentChanges()
    {
        var block = NewBlock("{\"v\":1,\"runs\":[{\"text\":\"first\",\"marks\":[]}]}");
        block.SearchText.Should().Be("first");

        block.UpdateContent(Content("{\"v\":1,\"runs\":[{\"text\":\"second words\",\"marks\":[]}]}"), Guid.NewGuid(), DateTimeOffset.UtcNow);

        block.SearchText.Should().Be("second words");
    }
}
