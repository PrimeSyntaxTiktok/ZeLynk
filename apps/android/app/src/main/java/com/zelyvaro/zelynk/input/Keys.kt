package com.zelyvaro.zelynk.input

import android.view.KeyEvent

/**
 * Codes de balayage PC (jeu 1) envoyés à l'hôte ; bit 0x100 = touche étendue (préfixe E0).
 * On envoie la position physique de la touche : c'est la disposition choisie dans Windows
 * (AZERTY, QWERTY…) qui donne le caractère, exactement comme un clavier branché au PC.
 * Le texte tapé au clavier virtuel du téléphone part en Unicode et ne dépend d'aucune disposition.
 */
object Keys {
    const val ESC = 0x01
    const val BACKSPACE = 0x0E
    const val TAB = 0x0F
    const val ENTER = 0x1C
    const val LCTRL = 0x1D
    const val LSHIFT = 0x2A
    const val LALT = 0x38
    const val SPACE = 0x39
    const val F1 = 0x3B
    const val UP = 0x148
    const val LEFT = 0x14B
    const val RIGHT = 0x14D
    const val DOWN = 0x150
    const val HOME = 0x147
    const val END = 0x14F
    const val PAGE_UP = 0x149
    const val PAGE_DOWN = 0x151
    const val INSERT = 0x152
    const val DELETE = 0x153
    const val LWIN = 0x15B
    const val PRINT = 0x137
    const val RALT = 0x138

    fun f(n: Int) = if (n <= 10) F1 + n - 1 else 0x57 + (n - 11) // F11 = 0x57, F12 = 0x58

    /** Codes evdev Linux (KeyEvent.getScanCode) au-delà du bloc principal → jeu 1 étendu. */
    private val evdevExtended = mapOf(
        96 to 0x11C, 97 to 0x11D, 98 to 0x135, 99 to 0x137, 100 to 0x138, 102 to 0x147, 103 to 0x148, 104 to 0x149,
        105 to 0x14B, 106 to 0x14D, 107 to 0x14F, 108 to 0x150, 109 to 0x151, 110 to 0x152, 111 to 0x153,
        125 to 0x15B, 126 to 0x15C, 127 to 0x15D,
    )

    private val byKeycode: Map<Int, Int> = buildMap {
        val letters = "QWERTYUIOP" to 0x10
        letters.first.forEachIndexed { i, c -> put(KeyEvent.KEYCODE_A + (c - 'A'), letters.second + i) }
        "ASDFGHJKL".forEachIndexed { i, c -> put(KeyEvent.KEYCODE_A + (c - 'A'), 0x1E + i) }
        "ZXCVBNM".forEachIndexed { i, c -> put(KeyEvent.KEYCODE_A + (c - 'A'), 0x2C + i) }
        for (d in 1..9) put(KeyEvent.KEYCODE_0 + d, 0x01 + d)
        put(KeyEvent.KEYCODE_0, 0x0B)
        put(KeyEvent.KEYCODE_MINUS, 0x0C); put(KeyEvent.KEYCODE_EQUALS, 0x0D); put(KeyEvent.KEYCODE_DEL, BACKSPACE)
        put(KeyEvent.KEYCODE_TAB, TAB); put(KeyEvent.KEYCODE_LEFT_BRACKET, 0x1A); put(KeyEvent.KEYCODE_RIGHT_BRACKET, 0x1B)
        put(KeyEvent.KEYCODE_ENTER, ENTER); put(KeyEvent.KEYCODE_CTRL_LEFT, LCTRL); put(KeyEvent.KEYCODE_SEMICOLON, 0x27)
        put(KeyEvent.KEYCODE_APOSTROPHE, 0x28); put(KeyEvent.KEYCODE_GRAVE, 0x29); put(KeyEvent.KEYCODE_SHIFT_LEFT, LSHIFT)
        put(KeyEvent.KEYCODE_BACKSLASH, 0x2B); put(KeyEvent.KEYCODE_COMMA, 0x33); put(KeyEvent.KEYCODE_PERIOD, 0x34)
        put(KeyEvent.KEYCODE_SLASH, 0x35); put(KeyEvent.KEYCODE_SHIFT_RIGHT, 0x36); put(KeyEvent.KEYCODE_NUMPAD_MULTIPLY, 0x37)
        put(KeyEvent.KEYCODE_ALT_LEFT, LALT); put(KeyEvent.KEYCODE_SPACE, SPACE); put(KeyEvent.KEYCODE_CAPS_LOCK, 0x3A)
        for (n in 1..12) put(KeyEvent.KEYCODE_F1 + n - 1, f(n))
        put(KeyEvent.KEYCODE_NUM_LOCK, 0x145); put(KeyEvent.KEYCODE_SCROLL_LOCK, 0x46)
        put(KeyEvent.KEYCODE_NUMPAD_7, 0x47); put(KeyEvent.KEYCODE_NUMPAD_8, 0x48); put(KeyEvent.KEYCODE_NUMPAD_9, 0x49)
        put(KeyEvent.KEYCODE_NUMPAD_SUBTRACT, 0x4A); put(KeyEvent.KEYCODE_NUMPAD_4, 0x4B); put(KeyEvent.KEYCODE_NUMPAD_5, 0x4C)
        put(KeyEvent.KEYCODE_NUMPAD_6, 0x4D); put(KeyEvent.KEYCODE_NUMPAD_ADD, 0x4E); put(KeyEvent.KEYCODE_NUMPAD_1, 0x4F)
        put(KeyEvent.KEYCODE_NUMPAD_2, 0x50); put(KeyEvent.KEYCODE_NUMPAD_3, 0x51); put(KeyEvent.KEYCODE_NUMPAD_0, 0x52)
        put(KeyEvent.KEYCODE_NUMPAD_DOT, 0x53); put(KeyEvent.KEYCODE_NUMPAD_ENTER, 0x11C); put(KeyEvent.KEYCODE_NUMPAD_DIVIDE, 0x135)
        put(KeyEvent.KEYCODE_ESCAPE, ESC); put(KeyEvent.KEYCODE_CTRL_RIGHT, 0x11D); put(KeyEvent.KEYCODE_ALT_RIGHT, RALT)
        put(KeyEvent.KEYCODE_SYSRQ, PRINT); put(KeyEvent.KEYCODE_MOVE_HOME, HOME); put(KeyEvent.KEYCODE_MOVE_END, END)
        put(KeyEvent.KEYCODE_PAGE_UP, PAGE_UP); put(KeyEvent.KEYCODE_PAGE_DOWN, PAGE_DOWN); put(KeyEvent.KEYCODE_INSERT, INSERT)
        put(KeyEvent.KEYCODE_FORWARD_DEL, DELETE); put(KeyEvent.KEYCODE_META_LEFT, LWIN); put(KeyEvent.KEYCODE_META_RIGHT, 0x15C)
        put(KeyEvent.KEYCODE_MENU, 0x15D); put(KeyEvent.KEYCODE_DPAD_UP, UP); put(KeyEvent.KEYCODE_DPAD_DOWN, DOWN)
        put(KeyEvent.KEYCODE_DPAD_LEFT, LEFT); put(KeyEvent.KEYCODE_DPAD_RIGHT, RIGHT)
    }

    /** Code de balayage pour un événement d'un clavier physique, ou 0 si la touche n'a pas d'équivalent PC. */
    fun scanFor(e: KeyEvent): Int {
        val sc = e.scanCode
        if (sc in 1..88 && sc != 84) return if (sc == 69) 0x145 else sc
        evdevExtended[sc]?.let { return it }
        return byKeycode[e.keyCode] ?: 0
    }

    fun isModifier(scan: Int) = scan in setOf(LCTRL, LSHIFT, LALT, 0x36, 0x11D, RALT, LWIN, 0x15C)
}
