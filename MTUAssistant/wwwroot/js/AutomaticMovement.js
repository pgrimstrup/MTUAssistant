// The first burstMoves Moves (speed bursts) cover double the per-Move distance.
export function automaticMoveReach(moves,burstMoves=0) {
    return moves+Math.min(moves,Math.max(0,burstMoves||0));
}
// Fewest Moves (1-3) whose reach covers the distance; none back on the starting square.
export function automaticMoveCount(distance,speed,burstMoves=0) {
    if (!Number.isFinite(distance) || !Number.isFinite(speed) || speed <= 0) return null;
    if (distance <= 0) return 0;
    const needed=Math.max(0,distance-.8)/speed-1e-9;
    for (let moves=1; moves<3; moves++) if (automaticMoveReach(moves,burstMoves) >= needed) return moves;
    return 3;
}
export const outOfRangeColour='#ffa500';
// The Moves a drag to this square selects and the circle to show for them. Moves chosen by hand
// (context.fixedMoves) stay, and the rest fill the free rows up to context.maxMoves. Past that
// the circle turns orange: the token is out of range. range is null when no Move is selected.
export function automaticMoveRange(context,column,row) {
    const distance=Math.hypot(column-context.column,row-context.row)*1.5;
    const needed=automaticMoveCount(distance,context.speed,context.burstMoves);
    if (needed === null) return null;
    const fixed=context.fixedMoves ?? 0, moves=Math.max(fixed,Math.min(needed,context.maxMoves ?? 3));
    const reach=context.speed*automaticMoveReach(moves,context.burstMoves);
    return {moves,range:moves === 0 ? null : {id:context.id,column:context.column,row:context.row,
        diameter:1.5+reach*2,colour:distance-.8 > reach+1e-9 ? outOfRangeColour : context.colour,isVisible:context.isVisible}};
}
