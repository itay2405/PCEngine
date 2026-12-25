/* A game with Lua built into its exe, without a single exported name; only for the self-test. */
#include <stdio.h>
#include <windows.h>
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"
int main(void)
{
    lua_State* L = luaL_newstate(); luaL_openlibs(L);
    if (luaL_dofile(L, "game.lua")) { printf("%s\n", lua_tostring(L, -1)); return 1; }
    for (;;) { lua_getglobal(L, "update"); if (lua_pcall(L, 0, 0, 0)) { printf("error %s\n", lua_tostring(L, -1)); fflush(stdout); lua_settop(L, 0); } lua_gc(L, LUA_GCSTEP, 20); Sleep(5); }
}
