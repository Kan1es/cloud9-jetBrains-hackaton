async function getJson(path) {
    const response = await fetch(path);
    if (!response.ok) throw new Error("Profile request failed");
    return response.json();
}

export async function loadProfile(seriesId, playerId, map) {
    if (!/^\d+$/.test(seriesId)) throw new Error("Invalid series ID");
    const query = new URLSearchParams({ playerId });
    if (map) query.set("map", map);
    const [match, response, feed] = await Promise.all([
        getJson(`api/matches/${seriesId}`),
        getJson(`api/operator/${seriesId}/profile?${query}`),
        map ? getJson(`api/operator/${seriesId}/positions?${query}`) : null
    ]);
    if (response.playerId !== playerId || !("profile" in response)) throw new Error("Invalid profile");
    return { maps: [...new Set(match.games.map(game => game.map).filter(Boolean))], response, feed };
}
