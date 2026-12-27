using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

/// <summary>
/// Regression coverage for the authenticated /feed shape that powers the personal Home page:
/// rich-text event titles and generatedPlaylists entries (wrapper + data playlist).
/// </summary>
internal static class PersonalizationTests
{
    public static Task FeedPersonalization()
    {
        const string json = """
        {
          "headlines": [{"type":"notification","id":"some-notification"}],
          "generatedPlaylists": [
            {"type":"recentTracks","ready":true,"notify":{},"data":{"playlistUuid":"ps.1","uid":1,"kind":101,"title":"Recently played for you","trackCount":20,"owner":{"uid":1,"name":"Owner"},"tracks":[{"id":"1","timestamp":"2026-12-27T00:00:00+00:00"}]}},
            {"type":"neverHeard","ready":true,"data":{"playlistUuid":"ps.2","uid":1,"kind":102,"title":"Things you have not heard","trackCount":30}},
            {"type":"notReady","ready":false,"data":{"playlistUuid":"ps.3","uid":1,"kind":103,"title":"Not ready"}}
          ],
          "days": [{
            "day": "2026-12-27",
            "events": [
              {
                "id": "e1", "type": "new-tracks-of-favorite-genre",
                "title": [{"type":"text","text":"Because you like "},{"type":"genre","text":"dance music","name":"dance"},{"type":"text","text":"? Try this"}],
                "tracks": [{"id":"10","title":"For You Track","artists":[{"id":1,"name":"A"}],"albums":[{"id":2,"title":"B"}]}]
              },
              {
                "id": "e2", "type": "recommended-tracks-by-artist-from-history",
                "title": [{"type":"artist","text":"Aria","id":164354},{"type":"text","text":": tracks you have not heard"}],
                "tracks": []
              },
              {
                "id": "e3", "type": "new-albums-of-favorite-genre",
                "title": [{"type":"genre","text":"Electronics","name":"electronics"},{"type":"text","text":": new releases"}],
                "albums": [{"id":"20","title":"For You Album","artists":[{"id":1,"name":"A"}]}]
              }
            ]
          }]
        }
        """;

        var feed = YandexJson.Deserialize<FeedResult>(json);
        T.NotNull(feed, "authenticated-style feed parsed");
        T.Equal(3, feed!.GeneratedPlaylists.Count, "all generatedPlaylists wrapper entries parsed");
        T.Equal("recentTracks", feed.GeneratedPlaylists[0].Type, "generated playlist type");
        T.Assert(feed.GeneratedPlaylists[0].Ready == true, "ready generated playlist marked ready");
        T.Equal("Recently played for you", feed.GeneratedPlaylists[0].Data?.Title, "generated playlist data title");
        T.Equal("ps.1", feed.GeneratedPlaylists[0].Data?.PlaylistUuid, "generated playlist uuid");
        T.Equal("101", feed.GeneratedPlaylists[0].Data?.Kind, "generated playlist kind");
        T.Equal("Things you have not heard", feed.GeneratedPlaylists[1].Data?.Title, "second generated playlist title");
        T.Assert(feed.GeneratedPlaylists[2].Ready == false && feed.GeneratedPlaylists[2].Data?.Title == "Not ready", "not-ready generated playlist is visible to the filter");
        T.Equal(3, feed.Days[0].Events.Count, "feed events parsed");

        // Rich-text segments must use the display "text", not the technical genre/artist "name".
        T.Equal("Because you like dance music? Try this", feed.Days[0].Events[0].Title, "genre rich title without technical name");
        T.Equal("Aria: tracks you have not heard", feed.Days[0].Events[1].Title, "artist rich title without duplicates");
        T.Equal("Electronics: new releases", feed.Days[0].Events[2].Title, "second genre rich title without technical name");

        var home = HomeData.Create(feed, null, null);
        T.Equal(2, home.GeneratedPlaylists.Count, "HomeData exposes only ready generated playlists with titles");
        T.Equal("Recently played for you", home.GeneratedPlaylists[0].Title, "HomeData generated playlist title");
        T.Equal("Things you have not heard", home.GeneratedPlaylists[1].Title, "HomeData second generated playlist title");
        T.Assert(home.Shelves.Any(s => s.Kind == "tracks" && s.Title == "Because you like dance music? Try this"), "personal track shelf title is clean");
        T.Assert(home.Shelves.Any(s => s.Kind == "albums" && s.Title == "Electronics: new releases"), "personal album shelf title is clean");
        T.Assert(home.Shelves.Any(s => s.Kind == "tracks" && s.Tracks.Count == 1 && s.Tracks[0].Title == "For You Track"), "personal track shelf carries tracks");
        T.Assert(home.Shelves.Any(s => s.Kind == "albums" && s.Albums.Count == 1 && s.Albums[0].Title == "For You Album"), "personal album shelf carries albums");
        return Task.CompletedTask;
    }
}
