namespace Cloud9.Components.Players;

public record PlayerLine(string Name, string Agent, string Map, string Side, int Rounds,
    int Kills, int Deaths, int Entries, int? Clutches, int? Trades)
{
    public static readonly PlayerLine[] Demo =
    [
        new("Nova","Killjoy","Ascent","Defense",12,11,6,2,1,3),
        new("Echo","Cypher","Ascent","Defense",12,9,7,1,null,4),
        new("Nova","Killjoy","Ascent","Attack",10,8,7,2,0,2),
        new("Echo","Cypher","Ascent","Attack",10,10,5,3,1,2),
        new("Nova","Sova","Haven","Defense",9,10,4,3,null,null),
        new("Echo","Jett","Haven","Defense",8,12,6,4,1,2),
        new("Echo","Jett","Haven","Attack",12,15,8,5,0,3)
    ];
}
