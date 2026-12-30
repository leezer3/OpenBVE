//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2025, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

//---------------------------------------------------------------------------------
// Qualcomm Snapdragon Game Super Resolution (SGSR) v1 fragment shader.
// Ported from the official GLSL release:
//   sgsr/v1/include/glsl/sgsr1_shader_mobile_edge_direction.frag
//
// Copyright (c) 2025, Qualcomm Innovation Center, Inc. All rights reserved.
//
// Redistribution and use in source and binary forms, with or without
// modification, are permitted provided that the following conditions are met:
//
// 1. Redistributions of source code must retain the above copyright notice,
//    this list of conditions and the following disclaimer.
// 2. Redistributions in binary form must reproduce the above copyright notice,
//    this list of conditions and the following disclaimer in the documentation
//    and/or other materials provided with the distribution.
// 3. Neither the name of the copyright holder nor the names of its contributors
//    may be used to endorse or promote products derived from this software
//    without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
// AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
// ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
// LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
// CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
// SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
// INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
// CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
// ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
// POSSIBILITY OF SUCH DAMAGE.
//
// SPDX-License-Identifier: BSD-3-Clause
//---------------------------------------------------------------------------------
// This is the official OperationMode 1 (RGBA) path with the edge-direction
// optimization enabled, both of which are the vendor defaults. Edge threshold
// is 8.0/255 and edge sharpness is 2.0 by default, matching the vendor README.
//
// The official shader is written for Vulkan's y-down texture coordinates and
// uses textureGather. GL 3.3 has no gather, so the four gather quads are
// expanded into their twelve individual texels. Coordinate math is kept in the
// official top-down space; fetchG maps a top-down texel to the GL y-up texture.
//---------------------------------------------------------------------------------

#version 330 core
uniform sampler2D uSrc;         // Low-resolution scene texture (LINEAR, CLAMP_TO_EDGE)
uniform vec2 uInputSize;        // Low-resolution input size in pixels
uniform vec2 uTexelStep;        // 1.0 / input size
uniform float uEdgeSharpness;   // 1.0 (minimum) .. 2.0 (official default / maximum)

in vec2 vUV;
out vec4 fragColor;

const float EdgeThreshold = 8.0 / 255.0;

float fetchG(ivec2 top)
{
	ivec2 gl = ivec2(top.x, int(uInputSize.y) - 1 - top.y);
	return texture(uSrc, (vec2(gl) + 0.5) * uTexelStep).g;
}

float fastLanczos2(float x)
{
	float wA = x - 4.0;
	float wB = x * wA - wA;
	wA *= wA;
	return wB * wA;
}

vec2 weightY(float dx, float dy, float c, vec3 data)
{
	float std = data.x;
	vec2 dir = data.yz;
	float edgeDis = dx * dir.y + dy * dir.x;
	float x = dx * dx + dy * dy + edgeDis * edgeDis * (clamp(c * c * std, 0.0, 1.0) * 0.7 - 1.0);
	float w = fastLanczos2(x);
	return vec2(w, w * c);
}

vec2 edgeDirection(float g1, float g2)
{
	vec2 delta = vec2(g1 + g2, g1 - g2);
	return delta * inversesqrt(dot(delta, delta) + 3.075740e-05);
}

void main()
{
	vec4 color = texture(uSrc, vUV);
	float colorG = color.g;

	vec2 uvTop = vec2(vUV.x, 1.0 - vUV.y);
	vec2 imgCoord = uvTop * uInputSize + vec2(-0.5, 0.5);
	vec2 imgPixel = floor(imgCoord);
	vec2 pl = imgCoord - imgPixel;
	ivec2 p = ivec2(imgPixel);

	// Official textureGather quads, expanded to individual top-down texels.
	// The Vulkan gather order maps to x=(i-1,j+1), y=(i,j+1), z=(i,j),
	// w=(i-1,j) for the left quad. The up/down taps come from two separate
	// gathers in the official shader, not from copies of the left/right taps.
	float leftX = fetchG(p + ivec2(-1,  1));
	float leftY = fetchG(p + ivec2( 0,  1));
	float leftZ = fetchG(p + ivec2( 0,  0));
	float leftW = fetchG(p + ivec2(-1,  0));
	float rightX = fetchG(p + ivec2( 1,  1));
	float rightY = fetchG(p + ivec2( 2,  1));
	float rightZ = fetchG(p + ivec2( 2,  0));
	float rightW = fetchG(p + ivec2( 1,  0));
	float upDownX = fetchG(p + ivec2( 0, -1));
	float upDownY = fetchG(p + ivec2( 1, -1));
	float upDownZ = fetchG(p + ivec2( 1,  2));
	float upDownW = fetchG(p + ivec2( 0,  2));

	float edgeVote = abs(leftZ - leftY) + abs(colorG - leftY) + abs(colorG - leftZ);
	if (edgeVote > EdgeThreshold)
	{
		float mean = (leftY + leftZ + rightX + rightW) * 0.25;
		leftX -= mean;
		leftY -= mean;
		leftZ -= mean;
		leftW -= mean;
		rightX -= mean;
		rightY -= mean;
		rightZ -= mean;
		rightW -= mean;
		upDownX -= mean;
		upDownY -= mean;
		upDownZ -= mean;
		upDownW -= mean;

		float sum = abs(leftX) + abs(leftY) + abs(leftZ) + abs(leftW) +
			abs(rightX) + abs(rightY) + abs(rightZ) + abs(rightW) +
			abs(upDownX) + abs(upDownY) + abs(upDownZ) + abs(upDownW);
		if (sum > 0.0)
		{
			float sumMean = 1.014185e+01 / sum;
			float std = sumMean * sumMean;
			vec2 dir = edgeDirection(rightX - leftZ, rightW - leftY);
			vec3 data = vec3(std, dir);

			vec2 aWY = weightY(pl.x, pl.y + 1.0, upDownX, data);
			aWY += weightY(pl.x - 1.0, pl.y + 1.0, upDownY, data);
			aWY += weightY(pl.x - 1.0, pl.y - 2.0, upDownZ, data);
			aWY += weightY(pl.x, pl.y - 2.0, upDownW, data);
			aWY += weightY(pl.x + 1.0, pl.y - 1.0, leftX, data);
			aWY += weightY(pl.x, pl.y - 1.0, leftY, data);
			aWY += weightY(pl.x, pl.y, leftZ, data);
			aWY += weightY(pl.x + 1.0, pl.y, leftW, data);
			aWY += weightY(pl.x - 1.0, pl.y - 1.0, rightX, data);
			aWY += weightY(pl.x - 2.0, pl.y - 1.0, rightY, data);
			aWY += weightY(pl.x - 2.0, pl.y, rightZ, data);
			aWY += weightY(pl.x - 1.0, pl.y, rightW, data);

			if (aWY.x != 0.0)
			{
				float finalY = aWY.y / aWY.x;
				float maxY = max(max(leftY, leftZ), max(rightX, rightW));
				float minY = min(min(leftY, leftZ), min(rightX, rightW));
				float deltaY = clamp(uEdgeSharpness * finalY, minY, maxY) - (colorG - mean);
				deltaY = clamp(deltaY, -23.0 / 255.0, 23.0 / 255.0);
				color.rgb = clamp(color.rgb + deltaY, 0.0, 1.0);
			}
		}
	}

	color.a = 1.0;
	fragColor = color;
}
