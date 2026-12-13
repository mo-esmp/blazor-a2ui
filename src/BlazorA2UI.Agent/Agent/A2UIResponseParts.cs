namespace BlazorA2UI.Agent;

/// <summary>
/// A part of a model's answer: text, an A2UI message, or an error in an A2UI JSON block.
/// </summary>
public abstract record A2UIResponsePart;

/// <summary>
/// Text the model wrote outside A2UI JSON blocks. While streaming, consecutive text parts are pieces of one text.
/// </summary>
/// <param name="Text">The text. It is the model's text: show it as text, never as markup.</param>
public sealed record A2UITextPart(string Text) : A2UIResponsePart;

/// <summary>
/// An A2UI message from a block, ready to check with <see cref="A2UIMessageValidator"/> and send to the renderer.
/// </summary>
/// <param name="Message">The message. Its envelope has been checked; its content has not.</param>
public sealed record A2UIMessagePart(JsonObject Message) : A2UIResponsePart;

/// <summary>
/// A block, or a message in it, that could not be read. The rest of the block is skipped, since later messages may
/// depend on the one that failed; messages before it were already returned.
/// </summary>
/// <param name="Error">What went wrong, written so it can be passed back to the model to correct its answer.</param>
public sealed record A2UIErrorPart(string Error) : A2UIResponsePart;

/// <summary>
/// A whole A2UI JSON block, returned only when <see cref="A2UIResponseParserOptions.Lossless"/> is on and only once the
/// block has closed.
/// </summary>
/// <remarks>
/// Inserting each block's <see cref="Source"/> into the text at its <see cref="Offset"/>, in order and counting the
/// sources already inserted, gives back the answer exactly as written. A consumer that drops a block can therefore put
/// its source back where it stood; for a <see cref="Wrapped"/> block that keeps a fenced code example visible.
/// </remarks>
/// <param name="Index">The block's place among the answer's blocks, counted from 0.</param>
/// <param name="Offset">
/// How many UTF-16 code units of text were returned before the block, so the block belongs at that point of the text.
/// </param>
/// <param name="Messages">
/// The block's messages, in order. Their envelopes have been checked; their content has not. When
/// <paramref name="Error"/> is set, these are only the messages read before the failure.
/// </param>
/// <param name="Error">
/// What went wrong, or null when the whole block was read. A block with an error should be dropped, since later
/// messages may depend on the one that failed.
/// </param>
/// <param name="Wrapped">
/// Whether a Markdown fence whose info string is <c>json</c> wrapped the block, so its fence lines are in
/// <paramref name="Source"/> rather than the text.
/// </param>
/// <param name="Source">
/// The characters taken out of the text for the block, exactly as written: its tags and JSON, and for a wrapped block
/// its fence lines and the whitespace joining them to the tags. A closing fence's line break stays in the text.
/// </param>
public sealed record A2UIBlockPart(
    int Index,
    int Offset,
    IReadOnlyList<JsonObject> Messages,
    string? Error,
    bool Wrapped,
    string Source) : A2UIResponsePart;

/// <summary>
/// Options for <see cref="A2UIResponseParser"/> and <see cref="A2UIResponseStream"/>.
/// </summary>
public sealed class A2UIResponseParserOptions
{
    /// <summary>
    /// Gets the messages a block may hold. A message of any other kind is an error. The default is
    /// <see cref="A2UIAgentMessages.Ui"/>, matching <see cref="A2UIPromptBuilder.AllowedMessages"/>.
    /// </summary>
    public A2UIAgentMessages AllowedMessages { get; init; } = A2UIAgentMessages.Ui;

    /// <summary>
    /// Gets the longest block accepted, in characters from the end of its open tag to the end of its close tag. The
    /// stream never reads more than this of one block's JSON. The default is one million.
    /// </summary>
    /// <remarks>
    /// A block past this limit is still followed, its strings included, to its own close tag. In lossless mode the
    /// stream keeps each block's <see cref="A2UIBlockPart.Source"/> until it returns the block, so the memory a block
    /// takes is bounded by <see cref="MaxAnswerLength"/>.
    /// </remarks>
    public int MaxBlockLength { get; init; } = 1_000_000;

    /// <summary>
    /// Gets the longest answer read in lossless mode, in characters. The stream reads the answer up to this length,
    /// ends it there as <see cref="A2UIResponseStream.Complete"/> would, so a block still open is returned with the
    /// error <c>The block was not closed.</c>, and then returns an <see cref="A2UIErrorPart"/> saying the rest was not
    /// read; it ignores every chunk after that. Within the limit, the text and sources give back the answer exactly. The
    /// default is four million. With <see cref="Lossless"/> off it is ignored.
    /// </summary>
    public int MaxAnswerLength { get; init; } = 4_000_000;

    /// <summary>
    /// Gets the most messages one answer may hold. The default is 1,000.
    /// </summary>
    public int MaxMessages { get; init; } = 1_000;

    /// <summary>
    /// Gets whether the answer is read losslessly: its text is returned exactly as written, every whitespace character
    /// included, and each block as one <see cref="A2UIBlockPart"/> once it closes, with its offset into that text.
    /// Only <see cref="A2UITextPart"/> and <see cref="A2UIBlockPart"/> are returned, and one last
    /// <see cref="A2UIErrorPart"/> when the answer is longer than <see cref="MaxAnswerLength"/>. The default is false, which reads
    /// the answer forgivingly into <see cref="A2UITextPart"/>, <see cref="A2UIMessagePart"/> and
    /// <see cref="A2UIErrorPart"/>. <see cref="A2UIResponseParser.ParseJson"/> ignores it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A block opens only at an open tag that begins a line, after at most three spaces, or that follows a Markdown
    /// fence line whose info string is <c>json</c> with only whitespace between them. An open tag anywhere else, and
    /// anything inside another Markdown code fence or inside a code span, is text. A code span may run across lines
    /// until a blank line ends its paragraph, and a code fence may open a list item, as in CommonMark. A line feed, a
    /// carriage return and the two together each end a line.
    /// </para>
    /// <para>
    /// A <c>json</c> fence followed, with only whitespace between, by an open tag wraps that block: its fence line and
    /// that whitespace belong to the block, not the text. A closing fence that follows the close tag, with only
    /// whitespace between, belongs to the block too, up to its line break. Without one, the text after the close tag is
    /// ordinary text.
    /// </para>
    /// <para>
    /// A block still open when the answer ends is returned with the error <c>The block was not closed.</c>
    /// </para>
    /// <para>
    /// So that the stream never holds text back for long, a fence line is read from its first 256 characters (a longer
    /// one never wraps a block, and opens or closes a code fence as those characters say), fewer than 256 whitespace
    /// characters may join a <c>json</c> fence line to its open tag, and a closing fence counts only when its line ends
    /// fewer than 256 characters after the close tag.
    /// </para>
    /// </remarks>
    public bool Lossless { get; init; }
}
