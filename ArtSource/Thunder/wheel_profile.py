"""Shared metre dimensions of the Thunder wheel and its distance textures."""

CONTACT_RADIUS = 0.625
SECTION_WIDTH = 0.454
TREAD_PITCHES = 28

# Radius, axial depth and opening half-width in eighths of a turn.
PRESSED_RIM = (
    (0.116, 0.127, 0.00), (0.139, 0.116, 0.00),
    (0.163, 0.102, 0.12), (0.185, 0.090, 0.255),
    (0.230, 0.077, 0.275), (0.258, 0.085, 0.20),
    (0.281, 0.095, 0.00), (0.295, 0.110, 0.00),
)


def tread_sections(index):
    """Axial position, outer radius and two angular offsets in tread pitches."""
    dx = 0.006 * (index % 2)
    centre = (
        (0.005, CONTACT_RADIUS, -0.31, 0.24),
        (0.026, CONTACT_RADIUS, -0.39, 0.40),
        (0.088 + dx, 0.621, -0.20, 0.53),
        (0.107 + dx, 0.617, -0.16, 0.34),
    )
    shoulder = (
        (0.110 + dx, 0.616, -0.29, 0.28),
        (0.136, 0.612, -0.38, 0.47),
        (0.172, 0.597, -0.28, 0.56),
        (0.202, 0.564, -0.20, 0.46),
        (0.219, 0.520 - 0.009 * (index % 2), -0.17, 0.24),
    )
    return centre, shoulder
