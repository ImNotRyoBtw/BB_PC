#!/usr/bin/env python3
"""Quita el relleno de IL2CPP/Ghidra de un .c para leerlo entero gastando menos.
Uso: python tools/audit/limpiar_c.py <archivo.c> [metodo]   (sin metodo: todo el archivo)
Solo quita: declaraciones de locales, inicializacion perezosa de clases/metadatos, barreras de GC, argumentos MethodInfo,
lineas en blanco y comentarios de Ghidra. Las condiciones, constantes, llamadas y asignaciones del juego quedan igual.
Ante una duda, manda el .c original."""
import re, sys
DECL = re.compile(r'^\s+(?:u?int|u?long|u?short|s?byte|char|bool|float|double|code|undefined\d*|ulonglong|longlong|u?int\d+)\s+(?:\*+\s*)?(?:\w+|\(\*\w+\))\s*(?:\[[^\]]*\]\s*)*;\s*$')
def limpiar(s):
    s = s.replace('\r', '')
    s = re.sub(r'\n[ \t]*/\* WARNING[^\n]*\*/', '', s)
    s = re.sub(r',\s*_?_?Method_\w+(?=\s*\))', '', s)                                   # MethodInfo como ultimo argumento
    s = re.sub(r'\(\s*_?_?Method_\w+\s*\)', '()', s)
    for _ in range(2):
        s = re.sub(r'\n[ \t]*if \(\*\(int \*\)\(_\w+_TypeInfo \+ 0xe0\) == 0\) \{\s*func_0x0263bc9c\([^;{}]*\);\s*\}', '', s)   # cctor
        s = re.sub(r'\n[ \t]*if \(\(\w*Ram[0-9a-f]+ & 1\) == 0\) \{(?:\s*func_0x0263bb28\([^;{}]*\);)*\s*\w*Ram[0-9a-f]+ = (?:1|true|\'\\x01\');\s*\}', '', s)
    s = re.sub(r'\n[ \t]*func_0x0263bad4\([^;{}]*\);', '', s)                             # barrera de GC
    s = '\n'.join(l.rstrip() for l in s.split('\n') if l.strip() and not DECL.match(l))
    return re.sub(r'\n(// ---- )', r'\n\n\1', s)
def main():
    s = open(sys.argv[1], encoding='utf-8', errors='replace').read()
    if len(sys.argv) > 2:
        p = [x for x in re.split(r'(?=^// ---- )', s, flags=re.M) if re.match(r'// ---- \S*::' + re.escape(sys.argv[2]) + r'\b', x)]
        if not p: sys.exit('metodo no encontrado')
        s = ''.join(p)
    sys.stdout.reconfigure(encoding='utf-8'); print(limpiar(s))
if __name__ == '__main__': main()
