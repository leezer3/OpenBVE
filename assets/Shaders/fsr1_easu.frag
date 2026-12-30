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
// AMD FidelityFX SUPER RESOLUTION [FSR 1] ::: EASU - v1.20210629
// Edge Adaptive Spatial Upscaling, first pass of the two-pass FSR 1.0 pipeline.
//
// Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved.
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files(the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions :
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.IN NO EVENT SHALL THE
// COPYRIGHT OWNER(S) AND CONTRIBUTORS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//---------------------------------------------------------------------------------
// The 12-tap kernel from ffx_fsr1.h is preserved. The four hardware gathers of
// the reference are replaced by twelve explicit sampler fetches at exact texel
// centers, which works on GL 3.3 and returns identical values with LINEAR
// filtering and CLAMP_TO_EDGE.
//---------------------------------------------------------------------------------

#version 330 core
uniform sampler2D uSrc;        // Low-resolution scene texture (LINEAR, CLAMP_TO_EDGE)
uniform vec4 uEasuCon0;        // xy = inputSize / outputSize, zw = 0.5 * inputSize / outputSize - 0.5
uniform vec2 uTexelStep;       // 1.0 / input size

in vec2 vUV;
out vec4 fragColor;

float APrxLoRcpF1(float a)
{
	return uintBitsToFloat(0x7ef07ebbu - floatBitsToUint(a));
}

float APrxLoRsqF1(float a)
{
	return uintBitsToFloat(0x5f347d74u - (floatBitsToUint(a) >> 1u));
}

float ARcpF1(float x)
{
	return 1.0 / x;
}

float ASatF1(float x)
{
	return clamp(x, 0.0, 1.0);
}

vec3 FsrTapFetch(ivec2 texel)
{
	return texture(uSrc, (vec2(texel) + 0.5) * uTexelStep).rgb;
}

void FsrEasuTapF(
	inout vec3 aC,
	inout float aW,
	vec2 off,
	vec2 dir,
	vec2 len,
	float lob,
	float clp,
	vec3 c)
{
	vec2 v;
	v.x = (off.x * (dir.x)) + (off.y * dir.y);
	v.y = (off.x * (-dir.y)) + (off.y * dir.x);
	v *= len;
	float d2 = v.x * v.x + v.y * v.y;
	d2 = min(d2, clp);
	float wB = (2.0 / 5.0) * d2 + (-1.0);
	float wA = lob * d2 + (-1.0);
	wB *= wB;
	wA *= wA;
	wB = (25.0 / 16.0) * wB + (-(25.0 / 16.0 - 1.0));
	float w = wB * wA;
	aC += c * w;
	aW += w;
}

void FsrEasuSetF(
	inout vec2 dir,
	inout float len,
	vec2 pp,
	bool biS, bool biT, bool biU, bool biV,
	float lA, float lB, float lC, float lD, float lE)
{
	float w = 0.0;
	if (biS) { w = (1.0 - pp.x) * (1.0 - pp.y); }
	if (biT) { w =           pp.x * (1.0 - pp.y); }
	if (biU) { w = (1.0 - pp.x) *           pp.y;  }
	if (biV) { w =           pp.x *           pp.y;  }
	float dc = lD - lC;
	float cb = lC - lB;
	float lenX = max(abs(dc), abs(cb));
	lenX = APrxLoRcpF1(lenX);
	float dirX = lD - lB;
	dir.x += dirX * w;
	lenX = ASatF1(abs(dirX) * lenX);
	lenX *= lenX;
	len += lenX * w;
	float ec = lE - lC;
	float ca = lC - lA;
	float lenY = max(abs(ec), abs(ca));
	lenY = APrxLoRcpF1(lenY);
	float dirY = lE - lA;
	dir.y += dirY * w;
	lenY = ASatF1(abs(dirY) * lenY);
	lenY *= lenY;
	len += lenY * w;
}

vec3 FsrEasuF(vec2 ip)
{
	vec2 pp = ip * uEasuCon0.xy + uEasuCon0.zw;
	vec2 fp = floor(pp);
	vec2 fracPp = pp - fp;
	ivec2 fi = ivec2(fp);

	vec3 b  = FsrTapFetch(fi + ivec2(0, -1));
	vec3 c  = FsrTapFetch(fi + ivec2(1, -1));
	vec3 e  = FsrTapFetch(fi + ivec2(-1, 0));
	vec3 f  = FsrTapFetch(fi + ivec2(0, 0));
	vec3 g  = FsrTapFetch(fi + ivec2(1, 0));
	vec3 h  = FsrTapFetch(fi + ivec2(2, 0));
	vec3 iT = FsrTapFetch(fi + ivec2(-1, 1));
	vec3 jT = FsrTapFetch(fi + ivec2(0, 1));
	vec3 kT = FsrTapFetch(fi + ivec2(1, 1));
	vec3 lT = FsrTapFetch(fi + ivec2(2, 1));
	vec3 nT = FsrTapFetch(fi + ivec2(0, 2));
	vec3 oT = FsrTapFetch(fi + ivec2(1, 2));

	float bL = b.b * 0.5 + (b.r * 0.5 + b.g);
	float cL = c.b * 0.5 + (c.r * 0.5 + c.g);
	float eL = e.b * 0.5 + (e.r * 0.5 + e.g);
	float fL = f.b * 0.5 + (f.r * 0.5 + f.g);
	float gL = g.b * 0.5 + (g.r * 0.5 + g.g);
	float hL = h.b * 0.5 + (h.r * 0.5 + h.g);
	float iL = iT.b * 0.5 + (iT.r * 0.5 + iT.g);
	float jL = jT.b * 0.5 + (jT.r * 0.5 + jT.g);
	float kL = kT.b * 0.5 + (kT.r * 0.5 + kT.g);
	float lL = lT.b * 0.5 + (lT.r * 0.5 + lT.g);
	float nL = nT.b * 0.5 + (nT.r * 0.5 + nT.g);
	float oL = oT.b * 0.5 + (oT.r * 0.5 + oT.g);

	vec2 dir = vec2(0.0);
	float len = 0.0;
	FsrEasuSetF(dir, len, fracPp, true, false, false, false, bL, eL, fL, gL, jL);
	FsrEasuSetF(dir, len, fracPp, false, true, false, false, cL, fL, gL, hL, kL);
	FsrEasuSetF(dir, len, fracPp, false, false, true, false, fL, iL, jL, kL, nL);
	FsrEasuSetF(dir, len, fracPp, false, false, false, true, gL, jL, kL, lL, oL);

	vec2 dir2 = dir * dir;
	float dirR = dir2.x + dir2.y;
	bool zro = dirR < (1.0 / 32768.0);
	dirR = APrxLoRsqF1(dirR);
	dirR = zro ? 1.0 : dirR;
	dir.x = zro ? 1.0 : dir.x;
	dir *= vec2(dirR);

	len = len * 0.5;
	len *= len;
	float stretch = (dir.x * dir.x + dir.y * dir.y) * APrxLoRcpF1(max(abs(dir.x), abs(dir.y)));
	vec2 len2 = vec2(1.0 + (stretch - 1.0) * len, 1.0 + (-0.5) * len);
	float lob = 0.5 + ((1.0 / 4.0 - 0.04) - 0.5) * len;
	float clp = APrxLoRcpF1(lob);

	vec3 min4 = min(min(min(f, g), jT), kT);
	vec3 max4 = max(max(max(f, g), jT), kT);

	vec3 aC = vec3(0.0);
	float aW = 0.0;
	FsrEasuTapF(aC, aW, vec2(0.0, -1.0) - fracPp, dir, len2, lob, clp, b);
	FsrEasuTapF(aC, aW, vec2(1.0, -1.0) - fracPp, dir, len2, lob, clp, c);
	FsrEasuTapF(aC, aW, vec2(-1.0, 1.0) - fracPp, dir, len2, lob, clp, iT);
	FsrEasuTapF(aC, aW, vec2(0.0, 1.0) - fracPp, dir, len2, lob, clp, jT);
	FsrEasuTapF(aC, aW, vec2(0.0, 0.0) - fracPp, dir, len2, lob, clp, f);
	FsrEasuTapF(aC, aW, vec2(-1.0, 0.0) - fracPp, dir, len2, lob, clp, e);
	FsrEasuTapF(aC, aW, vec2(1.0, 1.0) - fracPp, dir, len2, lob, clp, kT);
	FsrEasuTapF(aC, aW, vec2(2.0, 1.0) - fracPp, dir, len2, lob, clp, lT);
	FsrEasuTapF(aC, aW, vec2(2.0, 0.0) - fracPp, dir, len2, lob, clp, h);
	FsrEasuTapF(aC, aW, vec2(1.0, 0.0) - fracPp, dir, len2, lob, clp, g);
	FsrEasuTapF(aC, aW, vec2(1.0, 2.0) - fracPp, dir, len2, lob, clp, oT);
	FsrEasuTapF(aC, aW, vec2(0.0, 2.0) - fracPp, dir, len2, lob, clp, nT);

	return min(max4, max(min4, aC * ARcpF1(aW)));
}

void main()
{
	vec3 rgb = FsrEasuF(gl_FragCoord.xy - 0.5);
	fragColor = vec4(rgb, 1.0);
}
