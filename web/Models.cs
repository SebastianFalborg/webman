namespace WebMan.Web;

public record ChatMsgDto(int From, string Emote, long Ts);
public record StatsDto(long Visits, int Online);
public record WelcomeDto(int Me, List<string> Emotes, List<int> Users, List<ChatMsgDto> Recent);
