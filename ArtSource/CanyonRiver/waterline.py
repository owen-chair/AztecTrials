"""Shoreline samples shared by the opaque water surface and the canyon rock materials."""

import numpy as np
from scipy.spatial import Delaunay, cKDTree


def cut_waterline(vertices, faces, height):
    h = vertices[:, 1] - height
    sliced = faces[(h[faces].min(axis=1) < 0) & (h[faces].max(axis=1) >= 0)]
    if not len(sliced):
        return np.empty((0, 2, 2)), np.empty(0)
    tri = vertices[sliced]
    normals = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    slope = abs(normals[:, 1]) / np.maximum(np.linalg.norm(normals, axis=1), 1e-9)
    ends = np.empty((len(tri), 2, 2))
    n = np.zeros(len(tri), dtype=int)
    for a, b in ((0, 1), (1, 2), (2, 0)):
        ha, hb = h[sliced[:, a]], h[sliced[:, b]]
        crosses = (ha < 0) != (hb < 0)
        t = ha[crosses] / (ha[crosses] - hb[crosses])
        p = tri[crosses, a] + t[:, None] * (tri[crosses, b] - tri[crosses, a])
        ends[crosses, n[crosses]] = p[:, [0, 2]]
        n[crosses] += 1
    usable = (n == 2) & (np.linalg.norm(ends[:, 0] - ends[:, 1], axis=1) > 0.005)
    return ends[usable], slope[usable]


class Shoreline:
    def __init__(self, channel, banks, rock_sections):
        samples, normals, slopes = [], [], []
        for segments, slope, rock_center in [*banks.sections, *rock_sections]:
            if not len(segments):
                continue
            a, b = segments.transpose(1, 0, 2)
            delta = b - a
            size = np.linalg.norm(delta, axis=1)
            mid = (a + b) * 0.5
            normal = np.column_stack((delta[:, 1], -delta[:, 0])) / size[:, None]
            if rock_center is None:
                _, s, u = channel.height(mid)
                lo, hi = banks.at(s)
                interior = channel.at(s, (lo + hi) * 0.5)[:, [0, 2]] - mid
            else:
                interior = mid - rock_center
            normal[np.sum(normal * interior, axis=1) < 0] *= -1
            for start, edge, span, outward, incline in zip(a, delta, size, normal, slope):
                count = max(1, int(np.ceil(span / 0.40)))
                t = (np.arange(count) + 0.5) / count
                samples.extend(start + t[:, None] * edge)
                normals.extend([outward] * count)
                slopes.extend([incline] * count)
        points = np.asarray(samples)
        _, s, u = channel.height(points)
        # A cliff cut can also intersect the infinite extension of the surface beyond its ends.
        valid = (
            (u >= -0.035)
            & (u <= 1.035)
            & (np.linalg.norm(channel.at(s, u)[:, [0, 2]] - points, axis=1) < 0.45)
        )
        self.points = points[valid]
        self.normals = np.asarray(normals)[valid]
        self.slopes = np.asarray(slopes)[valid]
        self.tree = cKDTree(self.points)

    def attributes(self, xz, flow):
        # Small overlapping neighbourhoods remove triangle seams from the incident current
        # and the apparent submerged ledge. R stores signed distance across the contact.
        dist, ix = self.tree.query(xz, k=5)
        w = 1 / (0.16 + dist**2)
        w /= w.sum(axis=1, keepdims=True)
        direction = np.sum(self.normals[ix] * w[:, :, None], axis=1)
        direction /= np.maximum(np.linalg.norm(direction, axis=1, keepdims=True), 0.001)
        signed = np.sum((xz - self.points[ix[:, 0]]) * direction, axis=1)
        distance = np.copysign(dist[:, 0], signed)
        # Beyond the support strips the original river continues through bends and coves.
        distance[dist[:, 0] > 6.1] = 6.1
        attack = np.clip(0.46 - 0.55 * np.sum(direction * flow, axis=1), 0, 1)
        shelf = (self.slopes[ix] * w).sum(axis=1)
        return np.round(
            255 * np.column_stack((np.clip((6.0 - distance) / 7.2, 0, 1), attack, shelf, np.ones(len(xz))))
        )

    def surface(self, channel):
        from river_scenery import Mesh

        # Refine near actual cuts, including a short distance inside the rock for the
        # rising water. The rest of the kilometre-long ribbon keeps its coarse grid.
        _, keep = np.unique(np.floor(self.points / 3.60).astype(int), axis=0, return_index=True)
        support = np.concatenate(
            [self.points[keep] + d * self.normals[keep] for d in (-1.05, 0.18, 1.75, 5.5)]
        )
        _, s, u = channel.height(support)
        keep = (u > 0.001) & (u < 0.999)
        supports = np.column_stack((s[keep], u[keep]))
        mesh = Mesh()
        for a, b in zip(channel.s, channel.s[1:]):
            rows = np.linspace(a, b, 1 + int(np.ceil((b - a) / 12)))
            grid = np.stack(np.meshgrid(rows, np.linspace(0, 1, 7)), axis=-1).reshape(-1, 2)
            detail = supports[(supports[:, 0] > a + 0.24) & (supports[:, 0] < b - 0.24)]
            su = np.concatenate((grid, detail))
            width = np.linalg.norm(channel.at((a + b) * 0.5, 1) - channel.at((a + b) * 0.5, 0))
            local = su * np.array([1, width])
            _, ids = np.unique(np.round(local / 0.16).astype(int), axis=0, return_index=True)
            su, local = su[ids], local[ids]
            st, across = su.T
            world = channel.at(st, across)
            flow = (channel.at(st + 0.05, across) - world)[:, [0, 2]]
            flow /= np.maximum(np.linalg.norm(flow, axis=1, keepdims=True), 0.001)
            colors = self.attributes(world[:, [0, 2]], flow)
            widths = np.linalg.norm(channel.at(st, 1) - channel.at(st, 0), axis=1)
            mapped = np.array(
                [
                    mesh.point(p, (u0, s0 / channel.total), ((u0 - 0.5) * w, s0), c)
                    for p, u0, s0, w, c in zip(world, across, st, widths, colors)
                ]
            )
            tris = Delaunay(local).simplices.copy()
            shape = world[tris]
            winding = np.cross(shape[:, 1] - shape[:, 0], shape[:, 2] - shape[:, 0])[:, 1]
            tris[winding < 0] = tris[winding < 0, ::-1]
            mesh.indices.extend(mapped[tris[abs(winding) > 1e-7]].ravel())
        return mesh
