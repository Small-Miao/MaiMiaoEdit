using System.Text.Json;
using MaiEditor.Collaboration;

internal static class LegacyJournalTests
{
    public static void Run(Action<bool, string> check)
    {
        const string source = "&inote_5=(120){16}1-3[8:1]*-5[8:1],2,E";
        var author = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var levels = Enumerable.Range(1, 7).Select(_ => new LevelMap(0, 0, [])).ToArray();
        levels[4] = new(0, 0, [new(5000001, 0), new(5000002, 0)]);
        // Digests from the v2 host, before and after replacing the tap.
        var snapshot = new Sheet(0, source, levels, "C2CC9CF044B2D6FCD84F2A9AE2A8A82CB3BF315491E6F6077718287EC5F8B30E");
        var change = new ChangeSet(0, 1, author, operation, new(35, 1, "3"), [new(5, 0, 1, 1, [new(5000002, 1)])],
            "949660E5F597393D8A7A62BF54B398430634159AB29A623BECFB1C63639C46EB", [5000002]);
        var record = new CommitRecord(new(author, operation, true, 1), new string('A', 64), change);
        var file = Path.GetTempFileName();
        try
        {
            var checkpoint = JsonSerializer.Serialize(new { Snapshot = snapshot, Operations = Array.Empty<object>() });
            string original = checkpoint + "\n" + JsonSerializer.Serialize(record) + "\n";
            File.WriteAllText(file, original);
            check(new RoomJournal(file).ReadSource().EndsWith(",3,E"), "Recover the verified source without reindexing");
            var board = new RoomBoard(source, journal: new RoomJournal(file));
            var keys = board.Current.Map(5).Keys;
            check(board.Current.Source.EndsWith(",3,E") && keys.Length == 3 && keys[0] == new NoteKey(5000001, 0) &&
                keys[2] == new NoteKey(5000002, 1) && keys.Select(k => k.Id).Distinct().Count() == 3, "Replay before expanding legacy keys");
            check(File.ReadAllText(file) == original && board.Result(author, operation)?.Ok == true, "Recovery keeps receipts and does not write");
            var edit = new RoomEdit(Guid.NewGuid(), 5, 0, 1, 0, EditKind.Notes, [new(keys[2].Id, 1, "4", 125)]);
            check(board.Submit(author, RoomRole.Host, edit).Result.Ok && new RoomJournal(file).Read().Digest == board.Current.Digest &&
                board.Current.Source.EndsWith(",4,E"), "First new commit checkpoints the migrated map");
            File.WriteAllText(file, original.Replace(change.Digest, new string('0', 64)));
            try { new RoomJournal(file).Read(); check(false, "Reject corrupted legacy changes"); }
            catch (FormatException) { check(true, "Reject corrupted legacy changes"); }
        }
        finally { File.Delete(file); }
    }
}
