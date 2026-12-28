# Language tests: inputs and the outputs wanted

Each file is a list. `SentenceTests.cs` reads every one; add a line or a file and it is tested, with no code to write.

    Fido is a dog.                                  a statement: the answer wanted is "OK."
    What is Fido?  =>  Fido is a dog.               the answer wanted
    Fido is not brown.  =>  [fido->is.NOT->brown]   taken as told, and these relationships stored
    The dog is wet.  =>  not [dog->is->wet]         ... or not stored
    + No, Fido is black.                            typed in the Added box
    undo  =>  Undone: Fido is a dog.                the Undo button
    say in ES  =>  ...                              answers in Spanish from here (EN, FR; same: the input's language)
    # a comment

- Lines build on each other until a blank line. After it, the next line starts with a new UKS.
- Several lines of an answer are joined with " / ". An answer ending in "..." is only how it starts.
- `(today: ...)` at the end is a known gap: what is wanted isn't said yet, and this is said instead. It doesn't fail;
  the test's output lists it, and says so once the line is right. Any third answer fails.

Run them all: `dotnet test UKS.Tests/UKS.Tests.csproj -c Release --filter SentenceTests`
