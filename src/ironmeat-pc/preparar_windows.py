"""Prepare Iron Meat in place using the packaged Windows tools."""
import argparse
import json
import msvcrt
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import preparar


def long_path(path):
    name = str(path)
    if name.startswith('\\\\'):
        return Path('\\\\?\\UNC\\' + name[2:])
    return Path('\\\\?\\' + name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Comprobar si los datos ya están preparados')
    args = parser.parse_args()
    root = long_path(preparar.ROOT)
    manifest = json.loads((preparar.TOOLS / 'inputs.json').read_text(encoding='utf-8'))
    if args.check:
        installed = preparar.ready(root, manifest['recipe'], full=True)
        print('Datos preparados y verificados.' if installed else 'Preparación pendiente.')
        return 0 if installed else 4
    print('Iron Meat GOG | Preparador para Windows')
    print('Entrada: Iron Meat_Data y MonoBleedingEdge/etc originales en gamedata.')
    try:
        with (root / '.preparar-windows.lock').open('a+b') as lock:
            try:
                msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            except OSError:
                print('Ya hay una ventana preparando este port.')
                return 2
            preparar.install(root, manifest)
    except KeyboardInterrupt:
        print('\nPreparación cancelada. Abre el CMD para reanudar.')
        return 130
    except Exception as error:
        print(f'Preparación pendiente. {error}', file=sys.stderr)
        return 2
    return 0


if __name__ == '__main__':
    sys.exit(main())
