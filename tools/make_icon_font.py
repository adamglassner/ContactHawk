"""Builds ContactHawk's icon fonts from Microsoft's Fluent UI System Icons (MIT) and writes the matching C# constants.

Each icon gets a private-use code point; the app refers to icons by name through the Ic class (Models/Ic.cs),
e.g. Text="{x:Static m:Ic.Home}" in XAML or Ic.Home in code.

    python tools/make_icon_font.py <path to fluentui-system-icons/fonts>

Output: src/ContactHawk.Desktop/Assets/Fonts/ContactHawkIcons-{Regular,Filled}.ttf and src/ContactHawk.Desktop/Models/Ic.cs
"""
import json, sys
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables._c_m_a_p import cmap_format_4

# C# name -> Fluent icon name. Code points are assigned in this order from U+E000, so only ever append.
ICONS = [
    ('Home', 'home'),
    ('Add', 'add'),
    ('Check', 'checkmark'),
    ('Dismiss', 'dismiss'),
    ('Info', 'info'),
    ('Warning', 'warning'),
    ('Search', 'search'),
    ('Settings', 'settings'),
    ('Sun', 'weather_sunny'),
    ('Moon', 'weather_moon'),
    ('Cloud', 'cloud'),
    ('Save', 'save'),
    ('Share', 'share'),
    ('Export', 'arrow_export'),
    ('Import', 'arrow_import'),
    ('Download', 'arrow_download'),
    ('Upload', 'arrow_upload'),
    ('Folder', 'folder'),
    ('FolderOpen', 'folder_open'),
    ('FolderAdd', 'folder_add'),
    ('Star', 'star'),
    ('ChevronUp', 'chevron_up'),
    ('ChevronDown', 'chevron_down'),
    ('ChevronLeft', 'chevron_left'),
    ('ChevronRight', 'chevron_right'),
    ('More', 'more_horizontal'),
    ('Copy', 'copy'),
    ('Document', 'document'),
    ('Apps', 'apps'),
    ('Sync', 'arrow_sync'),
    ('Clock', 'clock'),
    ('Calendar', 'calendar_ltr'),
    ('Tag', 'tag'),
    ('Help', 'question_circle'),
    ('Code', 'code'),
    ('Delete', 'delete'),
    ('Eye', 'eye'),
    ('EyeOff', 'eye_off'),
    ('Lock', 'lock_closed'),
    ('Unlock', 'lock_open'),
    ('Link', 'link'),
    ('Filter', 'filter'),
    ('Sort', 'arrow_sort'),
    ('Sparkle', 'sparkle'),
    ('Person', 'person'),
    ('People', 'people'),
    ('Globe', 'globe'),
    ('Pencil', 'edit'),
    ('Options', 'options'),
    ('History', 'history'),
    ('Archive', 'archive'),
    ('Timer', 'timer'),
    ('Key', 'key'),
    ('ShieldLock', 'shield_lock'),
    ('PersonAdd', 'person_add'),
    ('Team', 'people_team'),
    ('ContactCard', 'contact_card'),
    ('ContactGroup', 'contact_card_group'),
    ('ContactLink', 'contact_card_link'),
    ('Mail', 'mail'),
    ('Call', 'call'),
    ('Phone', 'phone'),
    ('Chat', 'chat'),
    ('Video', 'video'),
    ('Location', 'location'),
    ('Map', 'map'),
    ('Building', 'building'),
    ('Briefcase', 'briefcase'),
    ('Cake', 'food_cake'),
    ('Gift', 'gift'),
    ('Heart', 'heart'),
    ('PersonHeart', 'person_heart'),
    ('HomePerson', 'home_person'),
    ('Note', 'note'),
    ('PersonNote', 'person_note'),
    ('CloudSync', 'cloud_sync'),
    ('Server', 'server'),
    ('HardDrive', 'hard_drive'),
    ('Laptop', 'laptop'),
    ('Devices', 'phone_laptop'),
    ('Merge', 'merge'),
    ('PeopleSwap', 'people_swap'),
    ('Community', 'people_community'),
    ('PersonLink', 'person_link'),
    ('PeopleLink', 'people_link'),
    ('CalendarStar', 'calendar_star'),
    ('CalendarPerson', 'calendar_person'),
    ('Database', 'database'),
    ('Extension', 'puzzle_piece'),
    ('Alert', 'alert'),
    ('QrCode', 'qr_code'),
    ('Flag', 'flag'),
    ('Wallet', 'wallet_credit_card'),
    ('Inbox', 'mail_inbox'),
    ('ChatMultiple', 'chat_multiple'),
    ('Earth', 'earth'),
    ('Desktop', 'desktop'),
    ('PersonCircle', 'person_circle'),
    ('Refresh', 'arrow_clockwise'),
    ('CheckCircle', 'checkmark_circle'),
    ('Open', 'open'),
    ('ArrowLeft', 'arrow_left'),
    ('TaskList', 'task_list_square_ltr'),
    ('Diversity', 'diversity'),
    ('Keyboard', 'keyboard'),
    ('Print', 'print'),
    ('Undo', 'arrow_undo'),
    ('Wand', 'wand'),
    ('PlugConnected', 'plug_connected'),
    ('PlugDisconnected', 'plug_disconnected'),
    ('PersonSync', 'person_sync'),
    ('CloudOff', 'cloud_off'),
    ('PeopleAdd', 'people_add'),
    ('PersonDelete', 'person_delete'),
    ('CalendarAdd', 'calendar_add'),
    ('ShieldCheck', 'shield_checkmark'),
    ('WindowNew', 'window_new'),
    ('Broom', 'broom'),
    ('DocumentText', 'document_text'),
    ('Table', 'table'),
    ('Pin', 'pin'),
]
CP = {name: 0xE000 + i for i, (name, _) in enumerate(ICONS)}


def build(src_dir, style, family, out_dir):
    names = json.load(open(f'{src_dir}/FluentSystemIcons-{style}.json'))
    font = TTFont(f'{src_dir}/FluentSystemIcons-{style}.ttf')
    cmap = font.getBestCmap()
    chosen = {}
    for name, fluent in ICONS:
        for size in (20, 24, 16, 28):
            key = f'ic_fluent_{fluent}_{size}_{style.lower()}'
            if key in names:
                chosen[CP[name]] = cmap[names[key]]
                break
        else:
            sys.exit(f'missing icon: {fluent} ({style})')
    opts = subset.Options()
    opts.glyph_names = True
    opts.notdef_outline = True
    opts.name_IDs = ['*']
    opts.layout_features = []
    sub = subset.Subsetter(opts)
    sub.populate(glyphs=sorted(set(chosen.values())))
    sub.subset(font)
    table = cmap_format_4(4)
    table.platformID, table.platEncID, table.language = 3, 1, 0
    table.cmap = chosen
    font['cmap'].tables = [table]
    for rec in font['name'].names:
        if rec.nameID in (1, 4, 16):
            rec.string = family
        elif rec.nameID == 6:
            rec.string = family.replace(' ', '')
        elif rec.nameID in (2, 17):
            rec.string = 'Regular'
    out = f'{out_dir}/ContactHawkIcons-{style}.ttf'
    font.save(out)
    print(out, len(chosen), 'icons')


def write_constants(path):
    lines = [
        '// Generated by tools/make_icon_font.py. Do not edit by hand; add icons there and re-run it.',
        'namespace ContactHawk.Models;',
        '',
        '/// <summary>Icon glyphs in the ContactHawk icon fonts (Fluent UI System Icons). XAML: {x:Static m:Ic.Home}.</summary>',
        'public static class Ic',
        '{',
    ]
    for name, fluent in ICONS:
        lines.append(f'    public const string {name} = "\\u{CP[name]:04X}"; // {fluent}')
    lines.append('}')
    open(path, 'w', newline='\n').write('\n'.join(lines) + '\n')
    print(path)


if __name__ == '__main__':
    src = sys.argv[1]
    out = 'src/ContactHawk.Desktop/Assets/Fonts'
    build(src, 'Regular', 'ContactHawk Icons', out)
    build(src, 'Filled', 'ContactHawk Icons Filled', out)
    write_constants('src/ContactHawk.Desktop/Models/Ic.cs')
